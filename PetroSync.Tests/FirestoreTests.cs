using Microsoft.AspNetCore.SignalR;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ProjetoIntegrador_Petroleo.Data;
using ProjetoIntegrador_Petroleo.Hubs;
using ProjetoIntegrador_Petroleo.Models;
using ProjetoIntegrador_Petroleo.Services;

namespace PetroSync.Tests;

public sealed class FirestoreTests : IDisposable
{
    private readonly SqliteConnection _conexao = new("Data Source=:memory:");
    private readonly AppDbContext _db;
    private readonly FirestoreOpcoes _config = new();
    private readonly DateTime _hora = new(2026, 11, 24, 23, 2, 10, 603, DateTimeKind.Utc);
    private static readonly CancellationToken Ct = CancellationToken.None;

    public FirestoreTests()
    {
        _conexao.Open();
        _db = Contexto();
        _db.Database.EnsureCreated();
    }

    private AppDbContext Contexto() => new(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_conexao).Options);
    private ColetorFirestore Coletor(AppDbContext? contexto = null) => new(contexto ?? _db,
        new FonteVazia(), Options.Create(_config), new EstadoNuvem(), null!);
    private DocumentoFirestore Documento(string id = "leitura-1") => new($"dispositivos/esp32-01/leituras/{id}", _hora, 30.125, 0.017);

    [Fact]
    public async Task ImportaCamposDaImagemSemInventarLimites()
    {
        Assert.Equal(2, (await Coletor().ImportarAsync(Documento(), Ct)).Count);
        _db.ChangeTracker.Clear();
        var leituras = await _db.Leituras.Include(l => l.Parametro).OrderBy(l => l.Id).ToListAsync();
        Assert.Equal(new[] { 30.125, 0.017 }, leituras.Select(l => l.Valor));
        Assert.All(leituras, l => { Assert.False(l.Simulada); Assert.Equal(_hora, l.DataHora); Assert.False(l.Parametro!.LimitesAtivos); });
        Assert.Equal("Bancada ARDUINO NANO", (await _db.Ativos.SingleAsync()).Nome);
        Assert.Empty(await _db.Alertas.ToListAsync());
    }

    [Fact]
    public async Task ReiniciarContextoNaoDuplicaLeituras()
    {
        await Coletor().ImportarAsync(Documento(), Ct);
        using var reiniciado = Contexto();
        Assert.Empty(await Coletor(reiniciado).ImportarAsync(Documento(), Ct));
        Assert.Equal(2, await reiniciado.Leituras.CountAsync());
    }

    [Fact]
    public async Task DocumentosComMesmoHorarioNaoSePerdem()
    {
        await Coletor().ImportarAsync(Documento("a"), Ct);
        await Coletor().ImportarAsync(Documento("b"), Ct);
        Assert.Equal(4, await _db.Leituras.CountAsync());
    }

    [Fact]
    public async Task DocumentoInvalidoNaoGravaMetadeDaMedicao()
    {
        await Assert.ThrowsAsync<ArgumentException>(() => Coletor().ImportarAsync(Documento() with { CorrenteA = double.NaN }, Ct));
        _db.ChangeTracker.Clear();
        Assert.Equal(0, await _db.Leituras.CountAsync());
        Assert.Equal(0, await _db.Ativos.CountAsync());
    }

    [Fact]
    public async Task UnidadeAlteradaNaoInterpretaCelsiusComoFahrenheit()
    {
        await Coletor().ImportarAsync(Documento(), Ct);
        var p = await _db.Parametros.SingleAsync(p => p.Nome == "Temperatura");
        p.Unidade = "°F";
        await _db.SaveChangesAsync();
        await Assert.ThrowsAsync<InvalidOperationException>(() => Coletor().ImportarAsync(Documento("b"), Ct));
        Assert.Equal(2, await _db.Leituras.CountAsync());
    }

    [Fact]
    public async Task BancoImpedeDuplicataMesmoForaDoColetor()
    {
        await Coletor().ImportarAsync(Documento(), Ct);
        var l = await _db.Leituras.FirstAsync();
        _db.Leituras.Add(new Leitura { ParametroId = l.ParametroId, Valor = 999, DataHora = _hora, OrigemChave = l.OrigemChave });
        await Assert.ThrowsAsync<DbUpdateException>(() => _db.SaveChangesAsync());
    }

    private async Task<Parametro> ParametroAsync()
    {
        var p = new Parametro { Nome = "Temperatura", Unidade = "°C", LimiteAtencao = 60, LimiteCritico = 80,
            Ativo = new Ativo { Nome = "Teste", Tag = "TESTE", Tipo = "Bomba" } };
        _db.Parametros.Add(p);
        await _db.SaveChangesAsync();
        return p;
    }

    [Fact]
    public async Task AlertasReaisESimuladosSaoIndependentes()
    {
        var p = await ParametroAsync();
        var processador = new ProcessadorLeituras(_db);
        await processador.RegistrarAsync(p, 90, _hora, true, Ct);
        await _db.SaveChangesAsync();
        await processador.RegistrarAsync(p, 90, _hora, false, Ct);
        await _db.SaveChangesAsync();
        Assert.Equal(2, await _db.Alertas.CountAsync());
        await processador.RegistrarAsync(p, 30, _hora.AddSeconds(5), false, Ct);
        await _db.SaveChangesAsync();
        Assert.Equal(StatusAlerta.Normalizado, (await _db.Alertas.SingleAsync(a => !a.Simulada)).Status);
        Assert.Equal(StatusAlerta.Ativo, (await _db.Alertas.SingleAsync(a => a.Simulada)).Status);
    }

    [Fact]
    public async Task HistoricoSimuladoNaoGeraAnomaliaReal()
    {
        var p = await ParametroAsync();
        for (var i = 0; i < 30; i++) _db.Leituras.Add(new Leitura { ParametroId = p.Id, Valor = 10 + i % 2, Simulada = true, DataHora = _hora.AddSeconds(i - 30) });
        await _db.SaveChangesAsync();
        await new ProcessadorLeituras(_db).RegistrarAsync(p, 50, _hora, false, Ct);
        await _db.SaveChangesAsync();
        Assert.Empty(await _db.Anomalias.ToListAsync());
    }

    [Fact]
    public async Task HistoricoRealDetectaAnomalia()
    {
        var p = await ParametroAsync();
        for (var i = 0; i < 30; i++) _db.Leituras.Add(new Leitura { ParametroId = p.Id, Valor = 10 + i % 2, Simulada = false, DataHora = _hora.AddSeconds(i - 30) });
        await _db.SaveChangesAsync();
        await new ProcessadorLeituras(_db).RegistrarAsync(p, 50, _hora, false, Ct);
        await _db.SaveChangesAsync();
        Assert.False((await _db.Anomalias.SingleAsync()).Simulada);
    }

    [Fact]
    public async Task LeituraAtrasadaNaoReabreAlerta()
    {
        var p = await ParametroAsync();
        var processador = new ProcessadorLeituras(_db);
        await processador.RegistrarAsync(p, 30, _hora, false, Ct);
        await _db.SaveChangesAsync();
        await processador.RegistrarAsync(p, 90, _hora.AddMinutes(-1), false, Ct);
        await _db.SaveChangesAsync();
        Assert.Empty(await _db.Alertas.ToListAsync());
        Assert.Equal(2, await _db.Leituras.CountAsync());
    }

    [Fact]
    public async Task TrocaDeFonteEsperaCicloEAcordaColetor()
    {
        var estado = new SimuladorEstado { Ativo = true };
        await estado.Trava.WaitAsync(Ct);
        var troca = estado.AlterarAsync(false, Ct);
        Assert.False(troca.IsCompleted);
        Assert.True(estado.Ativo);
        estado.Trava.Release();
        await troca;
        Assert.False(estado.Ativo);
        Assert.True(await estado.AguardarAsync(TimeSpan.Zero, Ct));
    }

    [Fact]
    public void CamposNumericosAceitamInteirosERejeitamTexto()
    {
        Assert.Equal(30, FonteFirestore.Numero(new Dictionary<string, object> { ["temperaturaC"] = 30L }, "temperaturaC"));
        Assert.Throws<InvalidDataException>(() => FonteFirestore.Numero(new Dictionary<string, object> { ["temperaturaC"] = "30,5" }, "temperaturaC"));
    }

    public void Dispose() { _db.Dispose(); _conexao.Dispose(); }

    private sealed class FonteVazia : IFonteFirestore
    {
        public async IAsyncEnumerable<DocumentoFirestore> LerAsync(DateTime? desde,
            [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
        { await Task.CompletedTask; yield break; }
    }
}
