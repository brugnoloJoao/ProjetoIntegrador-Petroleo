using System.Runtime.CompilerServices;
using Google.Cloud.Firestore;
using Microsoft.Extensions.Options;

namespace ProjetoIntegrador_Petroleo.Services;

public sealed record DocumentoFirestore(string Caminho, DateTime RegistradoEm, double TemperaturaC, double CorrenteA);

public interface IFonteFirestore
{
    IAsyncEnumerable<DocumentoFirestore> LerAsync(DateTime? desde, CancellationToken ct);
}

// Apenas leitura. O documento pai esp32-01 não precisa existir para consultar a subcoleção.
public sealed class FonteFirestore(IOptions<FirestoreOpcoes> opcoes) : IFonteFirestore
{
    private FirestoreDb? _db;

    public async IAsyncEnumerable<DocumentoFirestore> LerAsync(DateTime? desde,
        [EnumeratorCancellation] CancellationToken ct)
    {
        var config = opcoes.Value;
        _db ??= await new FirestoreDbBuilder
        {
            ProjectId = config.ProjetoId,
            DatabaseId = config.BancoId
        }.BuildAsync(ct);

        var colecao = _db.Collection(config.Colecao);
        // Na primeira conexão traz uma amostra recente, não todo o arquivo histórico.
        if (desde is null)
        {
            var iniciais = await colecao.OrderByDescending("registradoEm")
                .OrderByDescending(FieldPath.DocumentId)
                .Limit(Math.Clamp(config.LeiturasIniciais, 1, 1000)).GetSnapshotAsync(ct);
            foreach (var doc in iniciais.Documents.Reverse()) yield return Converter(doc);
            yield break;
        }

        Query query = colecao.WhereGreaterThanOrEqualTo("registradoEm", Timestamp.FromDateTime(desde.Value))
            .OrderBy("registradoEm").OrderBy(FieldPath.DocumentId).Limit(200);
        while (true)
        {
            var pagina = await query.GetSnapshotAsync(ct);
            foreach (var doc in pagina.Documents) yield return Converter(doc);
            if (pagina.Count < 200) yield break;
            // O snapshot desempata documentos com o mesmo horário, inclusive entre páginas.
            query = query.StartAfter(pagina.Documents[^1]);
        }
    }

    private static DocumentoFirestore Converter(DocumentSnapshot doc)
    {
        var dados = doc.ToDictionary();
        if (!dados.TryGetValue("registradoEm", out var data) || data is not Timestamp horario)
            throw new InvalidDataException($"Documento {doc.Id}: registradoEm deve ser um timestamp.");
        return new(doc.Reference.Path, horario.ToDateTime(), Numero(dados, "temperaturaC"), Numero(dados, "correnteA"));
    }

    public static double Numero(IReadOnlyDictionary<string, object> dados, string campo)
    {
        if (!dados.TryGetValue(campo, out var bruto) || bruto is not (double or long or int))
            throw new InvalidDataException($"Campo {campo} ausente ou não numérico.");
        var valor = Convert.ToDouble(bruto, System.Globalization.CultureInfo.InvariantCulture);
        if (!double.IsFinite(valor)) throw new InvalidDataException($"Campo {campo} não é finito.");
        return valor;
    }
}
