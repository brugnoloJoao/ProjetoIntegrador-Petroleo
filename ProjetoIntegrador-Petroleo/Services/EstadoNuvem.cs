namespace ProjetoIntegrador_Petroleo.Services;

public sealed record SituacaoNuvem(string Situacao, DateTime? UltimaConsulta, DateTime? UltimaLeitura);

public sealed class EstadoNuvem
{
    private SituacaoNuvem _atual = new("Aguardando conexão", null, null);
    public SituacaoNuvem Atual => Volatile.Read(ref _atual);
    public void Atualizar(string situacao, DateTime? consulta = null, DateTime? leitura = null)
    {
        var antes = Atual;
        Volatile.Write(ref _atual, new(situacao, consulta ?? antes.UltimaConsulta, leitura ?? antes.UltimaLeitura));
    }
}
