using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using ProjetoIntegrador_Petroleo.Hubs;
using ProjetoIntegrador_Petroleo.Services;

namespace ProjetoIntegrador_Petroleo.Controllers;

[Authorize]
public class SimuladorController(SimuladorEstado estado, EstadoNuvem nuvem, IHubContext<DashboardHub> hub) : Controller
{
    [HttpGet]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public IActionResult Estado()
    {
        var atual = nuvem.Atual;
        var desatualizada = atual.UltimaLeitura is null || DateTime.UtcNow - atual.UltimaLeitura > TimeSpan.FromSeconds(20);
        return Json(new { simulacao = estado.Ativo, atual.Situacao, atual.UltimaConsulta, atual.UltimaLeitura, desatualizada });
    }

    // Só liga: usado pelo aviso "forçar falha" da tela 3D.
    [HttpPost, ValidateAntiForgeryToken]
    [Authorize(Roles = "Engenheiro,Gestor")]
    public async Task<IActionResult> Ativar()
    {
        await estado.AlterarAsync(true, HttpContext.RequestAborted);
        await hub.Clients.All.SendAsync("EstadoSimuladorAlterado", new { ativo = true });
        return Ok(new { ativo = true });
    }

    [HttpPost, ValidateAntiForgeryToken]
    [Authorize(Roles = "Engenheiro,Gestor")]
    public async Task<IActionResult> Alternar(string? returnUrl)
    {
        await estado.AlterarAsync(null, HttpContext.RequestAborted);
        await hub.Clients.All.SendAsync("EstadoSimuladorAlterado", new { ativo = estado.Ativo });
        TempData["Sucesso"] = estado.Ativo
            ? "Leituras simuladas ativadas."
            : "Simulação desligada. Consultando as leituras da bancada na nuvem a cada 5 segundos.";

        return Url.IsLocalUrl(returnUrl)
            ? LocalRedirect(returnUrl!)
            : RedirectToAction("Index", "Home");
    }
}
