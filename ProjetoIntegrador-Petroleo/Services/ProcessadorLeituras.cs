using Microsoft.EntityFrameworkCore;
using ProjetoIntegrador_Petroleo.Data;
using ProjetoIntegrador_Petroleo.Models;

namespace ProjetoIntegrador_Petroleo.Services;

// Regras comuns às duas fontes. Nunca compara uma medição real com histórico simulado.
public sealed class ProcessadorLeituras(AppDbContext db)
{
    public async Task RegistrarAsync(Parametro p, double valor, DateTime horario, bool simulada,
        CancellationToken ct, string? chave = null, string? dispositivo = null)
    {
        if (!double.IsFinite(valor) || horario.Kind != DateTimeKind.Utc)
            throw new ArgumentException("Leitura precisa de valor finito e horário UTC.");

        var anteriores = db.Leituras.Where(l => l.ParametroId == p.Id && l.Simulada == simulada);
        // Uma leitura atrasada entra no histórico, mas não muda a condição atual do sensor.
        var atrasada = await anteriores.AnyAsync(l => l.DataHora > horario, ct);
        if (!atrasada)
        {
            await AvaliarAlertaAsync(p, valor, horario, simulada, ct);
            var ultimos = await anteriores.Where(l => l.DataHora <= horario)
                .OrderByDescending(l => l.DataHora).Take(30).Select(l => l.Valor).ToListAsync(ct);
            if (ultimos.Count >= 20)
            {
                var media = ultimos.Average();
                var desvio = Math.Sqrt(ultimos.Average(v => Math.Pow(v - media, 2)));
                var z = desvio < 0.0001 ? 0 : Math.Abs(valor - media) / desvio;
                if (z >= 3 && !await db.Anomalias.AnyAsync(a => a.ParametroId == p.Id
                    && a.Simulada == simulada && a.DataHora > horario.AddMinutes(-5), ct))
                    db.Anomalias.Add(new Anomalia
                    {
                        ParametroId = p.Id, ValorMedido = valor, Score = Math.Round(z, 2),
                        DataHora = horario, Simulada = simulada,
                        Descricao = $"Valor {valor:F1} {p.Unidade} fora do padrão recente (média {media:F1}, {z:F1} desvios-padrão)."
                    });
            }
        }

        db.Leituras.Add(new Leitura
        {
            ParametroId = p.Id, Valor = valor, DataHora = horario, Simulada = simulada,
            OrigemChave = chave, OrigemDispositivo = dispositivo
        });
    }

    private async Task AvaliarAlertaAsync(Parametro p, double valor, DateTime horario, bool simulada, CancellationToken ct)
    {
        if (!p.LimitesAtivos) return;
        Severidade? sev = valor >= p.LimiteCritico ? Severidade.Critico
            : valor >= p.LimiteAtencao ? Severidade.Atencao : null;
        var aberto = await db.Alertas.FirstOrDefaultAsync(a => a.ParametroId == p.Id
            && a.Simulada == simulada && a.Status != StatusAlerta.Normalizado, ct);

        if (sev is null)
        {
            // Na bancada, o retorno da medição confirma a normalização. OS não altera sensor físico.
            if (!simulada && aberto is not null) aberto.Status = StatusAlerta.Normalizado;
            return;
        }
        var limite = sev == Severidade.Critico ? p.LimiteCritico : p.LimiteAtencao;
        if (aberto is null)
            db.Alertas.Add(new Alerta
            {
                ParametroId = p.Id, ValorMedido = valor, LimiteViolado = limite,
                Severidade = sev.Value, Status = StatusAlerta.Ativo, DataHora = horario, Simulada = simulada
            });
        else if (sev == Severidade.Critico && aberto.Severidade == Severidade.Atencao)
        {
            aberto.Severidade = sev.Value;
            aberto.ValorMedido = valor;
            aberto.LimiteViolado = limite;
        }
    }

    public static object Mensagem(Parametro p, double valor, DateTime horario, bool simulada) => new
    {
        parametroId = p.Id, valor, dataHora = horario, simulada, nome = p.Nome, unidade = p.Unidade,
        limiteAtencao = p.LimitesAtivos ? (double?)p.LimiteAtencao : null,
        limiteCritico = p.LimitesAtivos ? (double?)p.LimiteCritico : null,
        limitesAtivos = p.LimitesAtivos, ativo = p.Ativo!.Nome, tagAtivo = p.Ativo.Tag
    };
}
