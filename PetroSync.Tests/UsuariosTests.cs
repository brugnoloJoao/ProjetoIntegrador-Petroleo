using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ProjetoIntegrador_Petroleo.Controllers;
using ProjetoIntegrador_Petroleo.Data;

namespace PetroSync.Tests;

public class UsuariosTests
{
    [Fact]
    public async Task GestorPodeDesativarEReativarOutraContaMasNaoAPropria()
    {
        using var conexao = new SqliteConnection("Data Source=:memory:");
        conexao.Open();
        var servicos = new ServiceCollection();
        servicos.AddLogging();
        servicos.AddDbContext<AppDbContext>(o => o.UseSqlite(conexao));
        servicos.AddIdentityCore<IdentityUser>().AddRoles<IdentityRole>().AddEntityFrameworkStores<AppDbContext>();
        using var provider = servicos.BuildServiceProvider();
        using var scope = provider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Database.EnsureCreatedAsync();
        var usuarios = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
        var gestor = new IdentityUser { UserName = "gestor@teste.com", Email = "gestor@teste.com" };
        var operador = new IdentityUser { UserName = "operador@teste.com", Email = "operador@teste.com" };
        Assert.True((await usuarios.CreateAsync(gestor)).Succeeded);
        Assert.True((await usuarios.CreateAsync(operador)).Succeeded);
        var contexto = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(new[] {
                new Claim(ClaimTypes.NameIdentifier, gestor.Id), new Claim(ClaimTypes.Role, "Gestor")
            }, "teste"))
        };
        var controller = new UsuariosController(usuarios)
        {
            ControllerContext = new ControllerContext { HttpContext = contexto },
            TempData = new TempDataDictionary(contexto, new TempDataEmMemoria())
        };
        var stamp = operador.SecurityStamp;
        Assert.IsType<RedirectToActionResult>(await controller.AlterarSituacao(operador.Id, false));
        Assert.True(await usuarios.IsLockedOutAsync(operador));
        Assert.NotEqual(stamp, operador.SecurityStamp);
        Assert.IsType<RedirectToActionResult>(await controller.AlterarSituacao(operador.Id, true));
        Assert.False(await usuarios.IsLockedOutAsync(operador));
        await controller.AlterarSituacao(gestor.Id, false);
        Assert.False(await usuarios.IsLockedOutAsync(gestor));
        Assert.NotNull(controller.TempData["Erro"]);
        Assert.IsType<NotFoundResult>(await controller.AlterarSituacao("inexistente", false));
    }

    [Fact]
    public void AlteracaoExigeGestorPostEAntifalsificacao()
    {
        Assert.Equal("Gestor", Assert.Single(typeof(UsuariosController).GetCustomAttributes(typeof(AuthorizeAttribute), true).Cast<AuthorizeAttribute>()).Roles);
        var metodo = typeof(UsuariosController).GetMethod(nameof(UsuariosController.AlterarSituacao))!;
        Assert.NotEmpty(metodo.GetCustomAttributes(typeof(HttpPostAttribute), true));
        Assert.NotEmpty(metodo.GetCustomAttributes(typeof(ValidateAntiForgeryTokenAttribute), true));
    }

    private sealed class TempDataEmMemoria : ITempDataProvider
    {
        public IDictionary<string, object> LoadTempData(HttpContext context) => new Dictionary<string, object>();
        public void SaveTempData(HttpContext context, IDictionary<string, object> values) { }
    }
}
