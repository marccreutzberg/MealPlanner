using Hangfire;
using MealPlanner.Api.Common.Auth;
using MealPlanner.Api.Common.Data;
using MealPlanner.Api.Common.Jobs;
using MealPlanner.Api.Common.Web;
using MealPlanner.Api.Features.ApiKeys;
using MealPlanner.Api.Features.Auth;
using MealPlanner.Api.Features.LocalOffers;
using MealPlanner.Api.Features.MealPlans;
using MealPlanner.Api.Features.Offers;
using MealPlanner.Api.Features.Recipes;
using MealPlanner.Api.Features.ShoppingList;
using MealPlanner.Api.Features.Staples;
using MealPlanner.Api.Features.Trips;
using MealPlanner.Api.Mcp;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();
builder.AddSqlServerDbContext<AppDbContext>("mealplanner", configureDbContextOptions: options => options
    .UseSeeding((db, _) => SeedData.Seed(db))
    .UseAsyncSeeding((db, _, ct) => SeedData.SeedAsync(db, ct)));
builder.AddAuth();
builder.AddHangfireJobs();

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddOffers();
builder.Services.AddLocalOffers();
builder.Services.AddShoppingList();
builder.Services.AddTrips();
builder.Services.AddRecipes();
builder.Services.AddMealPlans();
builder.Services.AddStaples();

builder.Services.AddHttpContextAccessor();
builder.Services.AddMcpServer()
    .WithHttpTransport()
    .WithTools<OfferTools>()
    .WithTools<LocalOfferTools>()
    .WithTools<ShoppingListTools>()
    .WithTools<TripTools>()
    .WithTools<MealTools>();

var app = builder.Build();

// Before anything else touches the database, including Hangfire's schema setup below.
await app.MigrateDatabaseAsync();

app.UseForwardedHeaders();
app.UseSpaFiles();
app.UseJobsDashboardTunnelBlock();
app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();

app.MapDefaultEndpoints();
app.MapJobsDashboard();
FetchOffersJob.Schedule(app.Services.GetRequiredService<IRecurringJobManager>());
MaterializeLocalOffersJob.Schedule(app.Services.GetRequiredService<IRecurringJobManager>());

app.MapAuth();
app.MapApiKeys();
app.MapOffers();
app.MapLocalOffers();
app.MapShoppingList();
app.MapTrips();
app.MapRecipes();
app.MapMealPlans();
app.MapStaples();

// Claude connector: API key only (header X-Api-Key). Cloudflare restricts /mcp to Anthropic's IP ranges.
app.MapMcp("/mcp").RequireAuthorization(Policies.ApiKey);

// The Angular PWA (web/), built into wwwroot.
app.MapSpaFallback();

app.Run();
