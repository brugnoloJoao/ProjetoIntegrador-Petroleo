using System.Globalization;
using Microsoft.EntityFrameworkCore;
using ProjetoIntegrador_Petroleo.Data;
using ProjetoIntegrador_Petroleo.Hubs;
using ProjetoIntegrador_Petroleo.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Authentication;

// O servidor na nuvem não tem idioma configurado: fixa o português para números e datas.
var portugues = CultureInfo.GetCultureInfo("pt-BR");
CultureInfo.DefaultThreadCurrentCulture = portugues;
CultureInfo.DefaultThreadCurrentUICulture = portugues;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddControllersWithViews(options =>
{
    var mensagens = options.ModelBindingMessageProvider;
    mensagens.SetValueMustNotBeNullAccessor(_ => "Preencha este campo.");
    mensagens.SetValueIsInvalidAccessor(valor => $"Valor inválido: {valor}");
    mensagens.SetAttemptedValueIsInvalidAccessor((valor, _) => $"Valor inválido: {valor}");
    mensagens.SetNonPropertyAttemptedValueIsInvalidAccessor(valor => $"Valor inválido: {valor}");
    mensagens.SetValueMustBeANumberAccessor(_ => "Informe um número.");
});

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseSqlServer(
        builder.Configuration.GetConnectionString("DefaultConnection"),
        sql => sql.EnableRetryOnFailure()
    ));

builder.Services.AddDefaultIdentity<IdentityUser>(options =>
{
    options.SignIn.RequireConfirmedAccount = false;
    options.Password.RequiredLength = 8;
})
.AddRoles<IdentityRole>()
.AddEntityFrameworkStores<AppDbContext>();

builder.Services.ConfigureApplicationCookie(o =>
{
    o.ExpireTimeSpan = TimeSpan.FromHours(8);   // sessão expira (RNF3)
    o.SlidingExpiration = true;
    o.LoginPath = "/Identity/Account/Login";
    o.AccessDeniedPath = "/Identity/Account/AccessDenied";
    o.Events.OnValidatePrincipal = async contexto =>
    {
        var usuarios = contexto.HttpContext.RequestServices.GetRequiredService<UserManager<IdentityUser>>();
        var usuario = await usuarios.GetUserAsync(contexto.Principal!);
        if (usuario == null || await usuarios.IsLockedOutAsync(usuario))
        {
            contexto.RejectPrincipal();
            await contexto.HttpContext.SignOutAsync(IdentityConstants.ApplicationScheme);
            return;
        }
        await SecurityStampValidator.ValidatePrincipalAsync(contexto);
    };
});

builder.Services.AddSingleton<SimuladorEstado>();
builder.Services.AddSingleton<Maquina3DControleEstado>();
builder.Services.Configure<FirestoreOpcoes>(builder.Configuration.GetSection("Firestore"));
builder.Services.AddSingleton<IFonteFirestore, FonteFirestore>();
builder.Services.AddSingleton<EstadoNuvem>();
builder.Services.AddScoped<ColetorFirestore>();
builder.Services.AddScoped<ProcessadorLeituras>();
builder.Services.AddScoped<PlanejamentoManutencao>();
builder.Services.AddScoped<RegistroOcorrencias>();
builder.Services.AddHostedService<SimuladorLeituras>();
builder.Services.AddHostedService<AquecimentoInicial>();

builder.Services.AddSignalR();

var app = builder.Build();


// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
}

app.Use(async (ctx, next) =>
{
    if (ctx.Request.Path.StartsWithSegments("/Identity/Account/Register", StringComparison.OrdinalIgnoreCase))
    {
        ctx.Response.Redirect("/Identity/Account/Login");
        return;
    }
    await next();
});

// Also serve physical files directly so newly added frontend assets remain available
// even when a development static-asset manifest is stale.
app.UseStaticFiles();

app.UseRouting();

app.UseAuthentication();
app.UseAuthorization();

app.MapStaticAssets();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}")
    .WithStaticAssets();

app.MapRazorPages();
app.MapHub<DashboardHub>("/hubs/dashboard");


using (var scope = app.Services.CreateAsyncScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

    await db.Database.MigrateAsync();

    await IdentitySeed.ExecutarAsync(scope.ServiceProvider);
    await DemoDataSeed.ExecutarAsync(scope.ServiceProvider);
    var firestore = builder.Configuration.GetSection("Firestore").Get<FirestoreOpcoes>() ?? new();
    if (firestore.Ativo)
        await CadastroBancada.GarantirAsync(db, firestore, CancellationToken.None);
}


app.Run();
