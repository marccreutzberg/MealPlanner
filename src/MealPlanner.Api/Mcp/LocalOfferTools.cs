using System.ComponentModel;
using MealPlanner.Api.Common.Auth;
using MealPlanner.Api.Common.Results;
using MealPlanner.Api.Features.LocalOffers;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace MealPlanner.Api.Mcp;

/// <summary>
/// MCP tools for local offers: prices in the household's local stores that are not in the chains' catalogues on Tjek.
/// Each tool calls the same handler as the HTTP endpoint, scoped to the household of the API key's user.
/// </summary>
[McpServerToolType]
public sealed class LocalOfferTools(IHttpContextAccessor http)
{
    private int HouseholdId => (http.HttpContext ?? throw new McpException("No request context")).User.GetHouseholdId();

    [McpServerTool(Name = "add_local_offer", Title = "Add a local offer", Destructive = false, Idempotent = false)]
    [Description("Adds a price seen in a local store that is not in the chain's catalogue (e.g. milk is always 7.99 in " +
                 "REMA 1000, Løvbjerg and Kvickly in Odder). One call can cover several stores; each store gets its own " +
                 "offer. The offer is tied to one existing ingredient (no keyword matching; use add_ingredient first " +
                 "for a new one) and then works like any other offer: search_offers finds it, and the shopping list and " +
                 "store selection use it. An earlier local offer on the same ingredient in the same store is ended. " +
                 "Without validTo the offer runs until it is ended and counts as an everyday price. isPermanent marks " +
                 "a price that never needs checking (it is never stale). The result lists the offers added and the " +
                 "ones ended.")]
    public async Task<AddLocalOffer.Response> AddLocalOfferAsync(
        AddLocalOffer.Handler handler,
        [Description("Parts of chain names, e.g. ['rema', 'løvbjerg', 'kvickly'].")] List<string> stores,
        [Description("Ingredient name in Danish, e.g. 'Mælk'. Must exist; an error suggests close names.")] string ingredient,
        [Description("Price in DKK for buyCount pieces, e.g. 7.99.")] decimal price,
        [Description("Heading in Danish as shown in the store, e.g. 'Letmælk 1 l'. Default: the ingredient's name.")] string? heading = null,
        [Description("How many pieces the price buys ('2 for 15': 2). Default 1.")] int buyCount = 1,
        [Description("Normal price of one piece, if known.")] decimal? prePrice = null,
        [Description("First day, yyyy-MM-dd. Default: today.")] DateOnly? validFrom = null,
        [Description("Last day, yyyy-MM-dd. Leave empty for a price that runs until further notice.")] DateOnly? validTo = null,
        [Description("Short note in Danish, e.g. 'Gælder kun i Odder'.")] string? note = null,
        [Description("True for a price that never needs checking, e.g. milk is always 7.99. Left out, a new price " +
                     "keeps the setting of the offer it replaces in that store.")] bool? isPermanent = null,
        CancellationToken cancellationToken = default) =>
        Unwrap(await handler.HandleAsync(
            new AddLocalOffer.Command(stores, ingredient, price, heading, buyCount, prePrice, validFrom, validTo, note,
                isPermanent),
            HouseholdId, cancellationToken));

    [McpServerTool(Name = "list_local_offers", Title = "List local offers", ReadOnly = true, Idempotent = true)]
    [Description("Lists the local offers in the household's stores, stale ones first. isStale means nobody has " +
                 "confirmed the price for more than 30 days (daysSinceConfirmed): ask the user whether it still holds, " +
                 "then use confirm_local_offer or end_local_offer. isPermanent offers are never stale. validTo null " +
                 "means the offer runs until it is ended.")]
    public async Task<ListLocalOffers.Response> ListLocalOffersAsync(
        ListLocalOffers.Handler handler,
        [Description("Part of a chain name, e.g. 'rema'.")] string? store = null,
        [Description("Also offers that were ended or have passed their last day.")] bool includeEnded = false,
        CancellationToken cancellationToken = default) =>
        Unwrap(await handler.HandleAsync(new ListLocalOffers.Query(store, includeEnded), HouseholdId, cancellationToken));

    [McpServerTool(Name = "confirm_local_offer", Title = "Confirm a local offer", Destructive = false, Idempotent = true)]
    [Description("Records that a local offer's price is still in the store today, so it is no longer stale. To change " +
                 "the price, use add_local_offer instead: it ends the old offer.")]
    public async Task<LocalOfferDto> ConfirmLocalOfferAsync(
        ConfirmLocalOffer.Handler handler,
        [Description("Local offer id from list_local_offers.")] int id,
        CancellationToken cancellationToken = default) =>
        Unwrap(await handler.HandleAsync(id, cancellationToken));

    [McpServerTool(Name = "update_local_offer", Title = "Change a local offer", Destructive = false, Idempotent = true)]
    [Description("Changes a local offer without ending it: isPermanent (a price that never needs checking, so it is " +
                 "never stale) and/or the note. Only the fields given change; an empty note removes it. To change the " +
                 "price, use add_local_offer instead: it ends the old offer.")]
    public async Task<LocalOfferDto> UpdateLocalOfferAsync(
        UpdateLocalOffer.Handler handler,
        [Description("Local offer id from list_local_offers.")] int id,
        [Description("True: never stale. False: stale again after 30 days without confirmation.")] bool? isPermanent = null,
        [Description("Short note in Danish; empty text removes it.")] string? note = null,
        CancellationToken cancellationToken = default) =>
        Unwrap(await handler.HandleAsync(new UpdateLocalOffer.Command(id, isPermanent, note), cancellationToken));

    [McpServerTool(Name = "end_local_offer", Title = "End a local offer", Destructive = true, Idempotent = true)]
    [Description("Ends a local offer that is no longer in the store. It leaves search, the shopping list and store " +
                 "selection within seconds; it stays in list_local_offers with includeEnded.")]
    public async Task<LocalOfferDto> EndLocalOfferAsync(
        EndLocalOffer.Handler handler,
        [Description("Local offer id from list_local_offers.")] int id,
        CancellationToken cancellationToken = default) =>
        Unwrap(await handler.HandleAsync(id, cancellationToken));

    // Expected errors go back to Claude as a readable tool error.
    private static T Unwrap<T>(Result<T> result) =>
        result.IsSuccess ? result.Value! : throw new McpException(result.Error!.Message);
}
