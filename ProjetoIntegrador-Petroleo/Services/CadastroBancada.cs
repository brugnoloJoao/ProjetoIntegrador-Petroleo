using Microsoft.EntityFrameworkCore;
using ProjetoIntegrador_Petroleo.Data;
using ProjetoIntegrador_Petroleo.Models;

namespace ProjetoIntegrador_Petroleo.Services;

public static class CadastroBancada
{
    public static async Task<List<Parametro>> GarantirAsync(AppDbContext db, FirestoreOpcoes config, CancellationToken ct)
    {
        var ativos = await db.Ativos.Include(a => a.Parametros).Where(a => a.Tag == config.TagAtivo).ToListAsync(ct);
        if (ativos.Count > 1) throw new InvalidOperationException("Há mais de um ativo com a tag da bancada.");
        var ativo = ativos.SingleOrDefault();
        if (ativo is null)
        {
            ativo = new Ativo { Nome = "Bancada ESP32", Tag = config.TagAtivo, Tipo = "Bancada de testes", Status = StatusAtivo.Operando };
            db.Ativos.Add(ativo);
        }
        foreach (var (nome, unidade) in new[] { ("Temperatura", "°C"), ("Corrente elétrica", "A") })
        {
            var encontrados = ativo.Parametros.Where(p => p.Nome == nome).ToList();
            if (encontrados.Count > 1 || encontrados.Any(p => p.Unidade != unidade))
                throw new InvalidOperationException($"Confira o parâmetro {nome} da bancada: deve ser único e usar {unidade}.");
            if (encontrados.Count == 0)
                ativo.Parametros.Add(new Parametro { Nome = nome, Unidade = unidade, LimitesAtivos = false });
        }
        await db.SaveChangesAsync(ct);
        return ativo.Parametros.Where(p => p.Nome is "Temperatura" or "Corrente elétrica").ToList();
    }
}
