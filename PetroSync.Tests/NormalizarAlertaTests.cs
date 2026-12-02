using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using ProjetoIntegrador_Petroleo.Data;
using ProjetoIntegrador_Petroleo.Models;
using ProjetoIntegrador_Petroleo.Services;

namespace PetroSync.Tests;

public class NormalizarAlertaTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task NormalizaEscopoEscolhidoReconheceUsuarioEDesligaFalha(bool equipamentoInteiro)
    {
        using var conexao = new SqliteConnection("Data Source=:memory:");
        await conexao.OpenAsync();
        using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(conexao).Options);
        await db.Database.EnsureCreatedAsync();
        var ativo = new Ativo { Nome = "Bomba", Tag = "B-1", Tipo = "Bomba" };
        var outro = new Ativo { Nome = "Outra", Tag = "B-2", Tipo = "Bomba" };
        var parametro = new Parametro { Ativo = ativo, Nome = "Pressão", Unidade = "bar" };
        var alerta = new Alerta { Parametro = parametro, Simulada = true };
        var real = new Alerta { Parametro = parametro, Simulada = false };
        var externo = new Alerta { Parametro = new Parametro { Ativo = outro, Nome = "Pressão", Unidade = "bar" } };
        db.Alertas.AddRange(alerta, real, externo);
        await db.SaveChangesAsync();
        var estado = new SimuladorEstado();
        var controles = new Maquina3DControleEstado();
        controles.Atualizar(ativo.Id, 15, true);
        var controller = new AlertasController(db, estado)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext {
                User = new ClaimsPrincipal(new ClaimsIdentity(new[] {
                    new Claim(ClaimTypes.NameIdentifier, "operador-id"),
                    new Claim(ClaimTypes.Name, "operador@teste.com")
                }, "teste"))
            } }
        };

        Assert.IsType<OkObjectResult>(await controller.Normalizar(
            equipamentoInteiro ? null : alerta.Id, equipamentoInteiro ? ativo.Id : null, controles));
        Assert.Equal(StatusAlerta.Normalizado, alerta.Status);
        Assert.Equal("operador@teste.com", alerta.ReconhecidoPorId);
        Assert.NotNull(alerta.ReconhecidoEm);
        Assert.Contains("Normalização forçada", alerta.Observacao);
        Assert.Equal(equipamentoInteiro ? StatusAlerta.Normalizado : StatusAlerta.Ativo, real.Status);
        Assert.Equal(StatusAlerta.Ativo, externo.Status);
        Assert.False(controles.Ler(ativo.Id).FalhaSimulada);
        Assert.Empty(await db.OrdensServico.ToListAsync());
        Assert.Equal(1, estado.Trava.CurrentCount);

        var reconhecidoEm = alerta.ReconhecidoEm;
        Assert.IsType<OkObjectResult>(await controller.Normalizar(alerta.Id, null, controles));
        Assert.Equal(reconhecidoEm, alerta.ReconhecidoEm);
        Assert.IsType<BadRequestObjectResult>(await controller.Normalizar(null, null, controles));
        Assert.IsType<BadRequestObjectResult>(await controller.Normalizar(alerta.Id, ativo.Id, controles));
        Assert.IsType<NotFoundResult>(await controller.Normalizar(int.MaxValue, null, controles));
    }
}
