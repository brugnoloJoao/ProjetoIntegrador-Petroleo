using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Options;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using ProjetoIntegrador_Petroleo.Data;
using ProjetoIntegrador_Petroleo.Services;

namespace PetroSync.Tests;

public sealed class SqlServerLocalFactAttribute : FactAttribute
{
    public SqlServerLocalFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("PETROSYNC_TEST_SQLSERVER") != "1")
            Skip = "Teste opcional com LocalDB: PETROSYNC_TEST_SQLSERVER=1.";
    }
}

public sealed class SqlServerFirestoreTests
{
    [SqlServerLocalFact]
    public async Task MigrationPreservaLimitesEImportacaoConcorrenteNaoDuplica()
    {
        var nome = "PetroSyncFirestoreTeste_" + Guid.NewGuid().ToString("N");
        var conexao = new SqlConnectionStringBuilder
        {
            DataSource = "(localdb)\\MSSQLLocalDB", InitialCatalog = nome,
            IntegratedSecurity = true, TrustServerCertificate = true, ConnectTimeout = 30
        }.ConnectionString;
        // Repete a configuração de chaves do AddDefaultIdentity usada pela aplicação.
        using var servicos = new ServiceCollection().Configure<IdentityOptions>(o => o.Stores.MaxLengthForKeys = 128).BuildServiceProvider();
        var opcoes = new DbContextOptionsBuilder<AppDbContext>().UseApplicationServiceProvider(servicos)
            .UseSqlServer(conexao, s => s.EnableRetryOnFailure()).Options;
        await using var db = new AppDbContext(opcoes);
        try
        {
            await db.GetService<IMigrator>().MigrateAsync("20261126040049_RotinasEChecklistOrdemServico");
            await db.Database.ExecuteSqlRawAsync("""
                INSERT INTO Ativos (Nome, Tag, Tipo, Status) VALUES ('Ativo anterior', 'ANTERIOR', 'Bomba', 0);
                INSERT INTO Parametros (AtivoId, Nome, Unidade, LimiteAtencao, LimiteCritico)
                VALUES (SCOPE_IDENTITY(), 'Temperatura', '°C', 60, 80);
                """);
            await db.Database.MigrateAsync();
            Assert.True((await db.Parametros.SingleAsync()).LimitesAtivos);

            var config = Options.Create(new FirestoreOpcoes());
            var doc = new DocumentoFirestore("dispositivos/esp32-01/leituras/concorrencia", DateTime.UtcNow, 30.125, 0.017);
            async Task Importar()
            {
                await using var outro = new AppDbContext(opcoes);
                await new ColetorFirestore(outro, null!, config, new EstadoNuvem(), null!).ImportarAsync(doc, CancellationToken.None);
            }
            await Task.WhenAll(Importar(), Importar());
            Assert.Equal(2, await db.Leituras.CountAsync());
            Assert.Equal(1, await db.Ativos.CountAsync(a => a.Tag == config.Value.TagAtivo));
            Assert.Equal(2, await db.Parametros.CountAsync(p => !p.LimitesAtivos));
        }
        finally
        {
            // Somente o banco temporário cujo nome foi gerado neste teste.
            await db.Database.EnsureDeletedAsync();
        }
    }
}
