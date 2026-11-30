
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using ProjetoIntegrador_Petroleo.Hubs;
using ProjetoIntegrador_Petroleo.Data;
using ProjetoIntegrador_Petroleo.Models;

namespace ProjetoIntegrador_Petroleo.Services;

public class SimuladorLeituras : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<SimuladorLeituras> _logger;
    private readonly IHubContext<DashboardHub> _hub;
    private readonly IConfiguration _config;
    private readonly SimuladorEstado _estado;
    private readonly Maquina3DControleEstado _controles;

    public SimuladorLeituras(
        IServiceScopeFactory scopeFactory,
        ILogger<SimuladorLeituras> logger,
        IHubContext<DashboardHub> hub,
        IConfiguration config,
        SimuladorEstado estado,
        Maquina3DControleEstado controles)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
        _hub = hub;
        _config = config;
        _estado = estado;
        _controles = controles;
    }

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        _estado.Ativo = _config.GetValue<bool>("Simulador:Ativo", true);

        var segundos = _config.GetValue<int>(
            "Simulador:IntervaloSegundos", 5);

        var intervalo = TimeSpan.FromSeconds(Math.Max(1, segundos));

        _logger.LogInformation(
            "Simulador iniciado. Intervalo: {Intervalo} segundos.",
            intervalo.TotalSeconds);

        // Aguarda a aplicação terminar de inicializar.
        await Task.Delay(TimeSpan.FromSeconds(5), ct);

        while (!ct.IsCancellationRequested)
        {
            await _estado.Trava.WaitAsync(ct);
            var ciclo = System.Diagnostics.Stopwatch.StartNew();
            var falhou = false;
            try
            {
                if (_estado.Ativo)
                    await GerarCicloAsync(ct);
                else
                {
                    using var scope = _scopeFactory.CreateScope();
                    using var prazo = CancellationTokenSource.CreateLinkedTokenSource(ct);
                    prazo.CancelAfter(TimeSpan.FromSeconds(15));
                    await scope.ServiceProvider.GetRequiredService<ColetorFirestore>().ConsultarAsync(prazo.Token);
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
            catch (Exception ex)
            {
                falhou = true;
                _logger.LogError(ex, "Erro na coleta de leituras");
                if (!_estado.Ativo)
                {
                    using var scope = _scopeFactory.CreateScope();
                    scope.ServiceProvider.GetRequiredService<EstadoNuvem>()
                        .Atualizar("Falha na conexão ou nos dados da nuvem");
                }
            }
            finally { _estado.Trava.Release(); }

            var espera = _estado.Ativo ? intervalo : TimeSpan.FromSeconds(
                Math.Max(1, _config.GetValue<int>("Firestore:IntervaloSegundos", 5)));
            if (!falhou) espera = TimeSpan.FromMilliseconds(Math.Max(0, (espera - ciclo.Elapsed).TotalMilliseconds));
            await _estado.AguardarAsync(espera, ct);
        }
    }

    // ---------- Ciclo de geração ----------
    private async Task GerarCicloAsync(CancellationToken ct)
    {
        using var scope = _scopeFactory.CreateScope();

        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var agora = DateTime.UtcNow;
        var processador = scope.ServiceProvider.GetRequiredService<ProcessadorLeituras>();
        var bancada = (_config.GetSection("Firestore").Get<FirestoreOpcoes>() ?? new()).TagAtivo;

        var parametros = await db.Parametros
            .Include(p => p.Ativo)
            .Where(p => p.Ativo!.Status == StatusAtivo.Operando && p.Ativo.Tag != bancada)
            .ToListAsync(ct);

        // Cada máquina tem sua própria velocidade e falha simulada.
        var controlesPorAtivo = parametros
            .Select(p => p.AtivoId)
            .Distinct()
            .ToDictionary(id => id, _controles.Ler);

        // Defeitos que ninguém consertou ainda: o valor fica neles até a OS ser encerrada.
        var emAberto = (await db.Alertas.AsNoTracking()
                .Where(a => a.Simulada && a.Status != StatusAlerta.Normalizado)
                .OrderByDescending(a => a.Severidade)
                .ToListAsync(ct))
            .GroupBy(a => a.ParametroId)
            .ToDictionary(g => g.Key, g => g.First());

        var novas = new List<object>();

        foreach (var p in parametros)
        {
            var valor = GerarValor(p, controlesPorAtivo[p.AtivoId], emAberto.GetValueOrDefault(p.Id));

            await processador.RegistrarAsync(p, valor, agora, true, ct);
            novas.Add(ProcessadorLeituras.Mensagem(p, valor, agora, true));
        }

        await db.SaveChangesAsync(ct);

        await _hub.Clients.All.SendAsync(
            "NovasLeituras", novas, ct);
    }

    // ---------- Geração do valor ----------
    private static double GerarValor(Parametro p, Maquina3DControleSnapshot controles, Alerta? defeito)
    {
        var nomeParametro = p.Nome.ToLowerInvariant();
        var proporcaoVelocidade = controles.Cadencia / Maquina3DControleEstado.CadenciaNominal;
        var impactoVelocidade = nomeParametro.Contains("vaz")
            ? proporcaoVelocidade
            : nomeParametro.Contains("vibra")
                ? Math.Pow(proporcaoVelocidade, 1.35)
                : 0.85 + proporcaoVelocidade * 0.15;
        var baseline = p.LimiteAtencao * 0.75 * impactoVelocidade;

        if (controles.FalhaSimulada)
        {
            if (nomeParametro.Contains("vibra") || nomeParametro.Contains("temper") || nomeParametro.Contains("press"))
            {
                var fatorFalha = 1.04 + Random.Shared.NextDouble() * 0.06;
                return Math.Round(Math.Max(p.LimiteCritico * fatorFalha, baseline), 2);
            }

            if (nomeParametro.Contains("vaz") || nomeParametro.Contains("flux"))
                return Math.Round(Math.Max(0, baseline * 0.35 + Gaussiano() * baseline * 0.01), 2);
        }

        if (defeito is not null)
            return ManterDefeito(p, defeito);

        // Funcionamento normal: pequena oscilação. Falhas só quando alguém força.
        return Math.Round(baseline + Gaussiano() * baseline * 0.03, 2);
    }

    // Mantém a leitura na faixa do alerta aberto (crítica ou de atenção).
    private static double ManterDefeito(Parametro p, Alerta defeito)
    {
        var ruido = 1 + Gaussiano() * 0.004;

        if (defeito.Severidade == Severidade.Critico)
        {
            var nivel = Math.Max(defeito.ValorMedido, p.LimiteCritico * 1.02);
            return Math.Round(Math.Max(nivel * ruido, p.LimiteCritico * 1.001), 2);
        }

        var teto = p.LimiteCritico > p.LimiteAtencao ? p.LimiteCritico : p.LimiteAtencao * 1.1;
        var folga = teto - p.LimiteAtencao;
        var valor = defeito.ValorMedido * ruido;
        valor = Math.Min(valor, teto - folga * 0.05);
        valor = Math.Max(valor, p.LimiteAtencao + folga * 0.05);
        return Math.Round(valor, 2);
    }

    // Distribuição normal (Box-Muller).
    private static double Gaussiano()
    {
        var u1 = 1.0 - Random.Shared.NextDouble();
        var u2 = Random.Shared.NextDouble();

        return Math.Sqrt(-2.0 * Math.Log(u1))
            * Math.Cos(2.0 * Math.PI * u2);
    }

}
