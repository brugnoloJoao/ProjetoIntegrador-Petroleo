using Microsoft.EntityFrameworkCore;
using ProjetoIntegrador_Petroleo.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;

namespace ProjetoIntegrador_Petroleo.Data
{
    // Classe de contexto do Entity Framework Core.
    // Ela faz a ponte entre a aplicação e o banco de dados.
    // É por meio dela que consultamos, inserimos, atualizamos e removemos dados.
    public class AppDbContext : IdentityDbContext<IdentityUser>
    { 
        // Construtor que recebe as opções de configuração do contexto,
        // como a connection string e o provedor do banco de dados (SQL Server).
        public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) 
        {
        
        }

        // Representa a tabela "Ativos" no banco de dados.
        // O tipo DbSet<Ativo> permite executar operações de consulta e persistência sobre a entidade Ativo.
        public DbSet<Ativo> Ativos => Set<Ativo>();
        public DbSet<Parametro> Parametros => Set<Parametro>();
        public DbSet<Leitura> Leituras => Set<Leitura>();
        public DbSet<Alerta> Alertas => Set<Alerta>();
        public DbSet<Anomalia> Anomalias => Set<Anomalia>();
        public DbSet<OrdemServico> OrdensServico => Set<OrdemServico>();
        public DbSet<RotinaManutencao> RotinasManutencao => Set<RotinaManutencao>();
        public DbSet<OrdemServicoItem> OrdensServicoItens => Set<OrdemServicoItem>();

        protected override void OnModelCreating(ModelBuilder builder)
        {
            base.OnModelCreating(builder);   // obrigatório se for IdentityDbContext

            builder.Entity<OrdemServico>()
                .HasOne(o => o.Operador)
                .WithMany()
                .HasForeignKey(o => o.OperadorId)
                .OnDelete(DeleteBehavior.SetNull);

            builder.Entity<RotinaManutencao>()
                .HasOne(r => r.Ativo)
                .WithMany()
                .HasForeignKey(r => r.AtivoId)
                .OnDelete(DeleteBehavior.Cascade);

            // Sem ação no banco para evitar dois caminhos de cascata até o item no SQL Server.
            builder.Entity<OrdemServicoItem>()
                .HasOne(i => i.RotinaManutencao)
                .WithMany()
                .HasForeignKey(i => i.RotinaManutencaoId)
                .OnDelete(DeleteBehavior.ClientSetNull);

            builder.Entity<Leitura>()
                .HasIndex(l => new { l.ParametroId, l.DataHora });

            builder.Entity<Parametro>().Property(p => p.LimitesAtivos).HasDefaultValue(true);
            builder.Entity<Leitura>().Property(l => l.OrigemChave).HasMaxLength(64);
            builder.Entity<Leitura>().Property(l => l.OrigemDispositivo).HasMaxLength(200);
            builder.Entity<Leitura>().HasIndex(l => l.OrigemChave).IsUnique()
                .HasFilter("[OrigemChave] IS NOT NULL");
            builder.Entity<Leitura>().HasIndex(l => new { l.OrigemDispositivo, l.DataHora });
        }
    }
}
