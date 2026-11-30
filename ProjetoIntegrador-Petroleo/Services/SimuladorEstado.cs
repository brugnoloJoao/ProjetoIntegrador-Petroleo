namespace ProjetoIntegrador_Petroleo.Services;

public sealed class SimuladorEstado
{
    public bool Ativo { get; set; }
    // A troca de fonte aguarda o ciclo atual e acorda o próximo imediatamente.
    public SemaphoreSlim Trava { get; } = new(1, 1);
    private readonly SemaphoreSlim _mudou = new(0, 1);

    public async Task AlterarAsync(bool? ativo, CancellationToken ct)
    {
        await Trava.WaitAsync(ct);
        try
        {
            Ativo = ativo ?? !Ativo;
            if (_mudou.CurrentCount == 0) _mudou.Release();
        }
        finally { Trava.Release(); }
    }

    public Task<bool> AguardarAsync(TimeSpan intervalo, CancellationToken ct) => _mudou.WaitAsync(intervalo, ct);
}
