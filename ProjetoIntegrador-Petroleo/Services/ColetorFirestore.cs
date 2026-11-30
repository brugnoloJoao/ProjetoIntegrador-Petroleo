using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ProjetoIntegrador_Petroleo.Data;
using ProjetoIntegrador_Petroleo.Hubs;

namespace ProjetoIntegrador_Petroleo.Services;

public sealed class ColetorFirestore(AppDbContext db, IFonteFirestore fonte,
    IOptions<FirestoreOpcoes> opcoes, EstadoNuvem estado, IHubContext<DashboardHub> hub)
{
    public async Task ConsultarAsync(CancellationToken ct)
    {
        var config = opcoes.Value;
        if (!config.Ativo)
        {
            estado.Atualizar("Coleta da nuvem desativada");
            return;
        }

        var ultima = await db.Leituras.Where(l => l.OrigemDispositivo == config.Origem)
            .MaxAsync(l => (DateTime?)l.DataHora, ct);
        var desde = ultima is null ? (DateTime?)null
            : DateTime.SpecifyKind(ultima.Value, DateTimeKind.Utc).AddSeconds(-Math.Max(0, config.SobreposicaoSegundos));
        var novas = 0;
        await foreach (var documento in fonte.LerAsync(desde, ct))
        {
            if (documento.RegistradoEm > DateTime.UtcNow.AddMinutes(5))
                throw new InvalidDataException("Leitura da nuvem com horário futuro; confira o relógio do dispositivo.");
            var mensagens = await ImportarAsync(documento, ct);
            novas += mensagens.Count;
            if (ultima is null || documento.RegistradoEm > ultima) ultima = documento.RegistradoEm;
            if (mensagens.Count > 0) await hub.Clients.All.SendAsync("NovasLeituras", mensagens, ct);
        }
        estado.Atualizar(novas > 0 ? "Nuvem conectada" : "Nuvem conectada · sem novas leituras",
            DateTime.UtcNow, ultima is null ? null : DateTime.SpecifyKind(ultima.Value, DateTimeKind.Utc));
    }

    public async Task<List<object>> ImportarAsync(DocumentoFirestore documento, CancellationToken ct)
    {
        var config = opcoes.Value;
        var chaves = new[] { Chave(config, documento.Caminho, "temperaturaC"), Chave(config, documento.Caminho, "correnteA") };
        if (await db.Leituras.CountAsync(l => chaves.Contains(l.OrigemChave!), ct) == 2) return [];
        // Os dois campos de um documento são salvos juntos. A chave única também protege reinícios.
        return await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            db.ChangeTracker.Clear();
            await using var transacao = await db.Database.BeginTransactionAsync(ct);
            if (db.Database.IsSqlServer())
                await db.Database.ExecuteSqlRawAsync("""
                    DECLARE @resultado int;
                    EXEC @resultado = sp_getapplock @Resource = 'PetroSync:Firestore',
                        @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 10000;
                    IF @resultado < 0 THROW 51000, 'Não foi possível obter o bloqueio de importação.', 1;
                    """, ct);

            var parametros = await CadastroBancada.GarantirAsync(db, config, ct);
            var processador = new ProcessadorLeituras(db);
            var mensagens = new List<object>();
            foreach (var (campo, nome, valor) in new[]
            {
                ("temperaturaC", "Temperatura", documento.TemperaturaC),
                ("correnteA", "Corrente elétrica", documento.CorrenteA)
            })
            {
                var chave = Chave(config, documento.Caminho, campo);
                if (await db.Leituras.AnyAsync(l => l.OrigemChave == chave, ct)) continue;
                var p = parametros.Single(p => p.Nome == nome);
                await processador.RegistrarAsync(p, valor, documento.RegistradoEm, false, ct, chave, config.Origem);
                mensagens.Add(ProcessadorLeituras.Mensagem(p, valor, documento.RegistradoEm, false));
            }
            await db.SaveChangesAsync(ct);
            await transacao.CommitAsync(ct);
            return mensagens;
        });
    }

    public static string Chave(FirestoreOpcoes config, string caminho, string campo) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{config.ProjetoId}/{config.BancoId}/{caminho}/{campo}")));
}
