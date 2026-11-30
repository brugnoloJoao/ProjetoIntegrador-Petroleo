namespace ProjetoIntegrador_Petroleo.Services;

public sealed class FirestoreOpcoes
{
    public bool Ativo { get; set; } = true;
    public string ProjetoId { get; set; } = "petrosync";
    public string BancoId { get; set; } = "(default)";
    public string DispositivoId { get; set; } = "esp32-01";
    public int IntervaloSegundos { get; set; } = 5;
    public int SobreposicaoSegundos { get; set; } = 60;
    public int LeiturasIniciais { get; set; } = 100;
    public string Colecao => $"dispositivos/{DispositivoId}/leituras";
    public string Origem => $"{ProjetoId}/{BancoId}/{DispositivoId}";
    public string TagAtivo => $"BANCADA-{DispositivoId.ToUpperInvariant()}";
}
