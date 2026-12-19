using System.ComponentModel;
using MealPlanner.Api.Common.Auth;
using MealPlanner.Api.Common.Results;
using MealPlanner.Api.Features.Offers;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace MealPlanner.Api.Mcp;

/// <summary>
/// MCP tools for offers. Each tool calls the same handler as the HTTP endpoint (spec 6), scoped to the
/// household of the API key's user.
/// </summary>
[McpServerToolType]
public sealed class OfferTools(IHttpContextAccessor http)
{
    private int HouseholdId => (http.HttpContext ?? throw new McpException("No request context")).User.GetHouseholdId();

    [McpServerTool(Name = "search_offers", Title = "Search offers", ReadOnly = true, Idempotent = true)]
    [Description("Searches this week's grocery offers from REMA 1000, Netto, Kvickly, Løvbjerg, Lidl and Coop 365 near the " +
                 "household. Texts are Danish. Fuzzy search on the offer heading and the matched ingredient " +
                 "(e.g. 'kyllingebryst', 'hakket oksekød', 'smør'). Each offer has chain, price, pre-price, first and " +
                 "last valid day, matched ingredients and conditions (app/membership required, max per customer). " +
                 "isEverydayPrice means a permanent low price (Lidl 'Fast lav pris'), not a campaign. price is for " +
                 "buyCount pieces ('2 for 15': buyCount 2, piecePrice 7.50); prePrice is the normal price of one piece, " +
                 "from Tjek or the offer text (REMA's price above the quantity limit, 'Normalpris', 'Før-pris'). " +
                 "discountPercent is the discount on one piece when the normal price is known; isSmallDiscount (under " +
                 "10 %) means the offer is no real saving. isLocal marks a price in the local store that is not in the " +
                 "chain's catalogue, entered with add_local_offer; a running one is an everyday price shown as valid " +
                 "for the next 7 days. catalogLink opens the offer in the chain's catalogue on eTilbudsavis; give it to the " +
                 "user when they want to see the offer.")]
    public async Task<SearchOffers.Response> SearchOffersAsync(
        SearchOffers.Handler handler,
        [Description("Free text in Danish. Leave empty to list offers.")] string? text = null,
        [Description("Part of a chain name, e.g. 'rema', 'netto', 'lidl', '365'.")] string? store = null,
        [Description("'today' = valid today, 'week' = valid on any of the next 7 days (default), 'upcoming' = starts after today.")] string period = "week",
        [Description("Only offers without an ingredient and not marked by hand; use this to find offers to map.")] bool onlyUnmapped = false,
        [Description("Max offers to return, 1-200.")] int limit = 30,
        CancellationToken cancellationToken = default)
    {
        if (!SearchOffers.TryParsePeriod(period, out var parsed))
            throw new McpException("period must be 'today', 'week' or 'upcoming'");

        var result = await handler.HandleAsync(new SearchOffers.Query(text, store, parsed, onlyUnmapped, limit),
            HouseholdId, cancellationToken);
        return Unwrap(result);
    }

    [McpServerTool(Name = "map_offer", Title = "Map offer to ingredients", Destructive = false, Idempotent = true)]
    [Description("Maps an offer to one or more ingredients by hand, e.g. after search_offers with onlyUnmapped. " +
                 "The mapping is never overwritten by the daily fetch. With exactly one ingredient a keyword is saved " +
                 "(default: the first part of the heading) and all other offers are re-matched, so similar offers get " +
                 "the ingredient too. Pass an empty list to mark non-food or a wrong match as 'no ingredient'. " +
                 "Unknown ingredient names are created when a category is given (Danish category names: Frugt og grønt, " +
                 "Brød, Kød, fisk og fjerkræ, Pålæg, Mejeri, Kolonial, Frost, Drikkevarer, Slik og snacks, Husholdning, " +
                 "Personlig pleje, Andet).")]
    public async Task<MapOffer.Response> MapOfferAsync(
        MapOffer.Handler handler,
        [Description("Offer id from search_offers.")] int offerId,
        [Description("Ingredient names in Danish, e.g. ['Smør']. Empty list = no ingredient.")] List<string> ingredients,
        [Description("Keyword to save instead of the heading's first part, e.g. 'smør'. Only with one ingredient.")] string? keyword = null,
        [Description("Category for ingredients that do not exist yet.")] string? category = null,
        CancellationToken cancellationToken = default)
    {
        var result = await handler.HandleAsync(new MapOffer.Command(offerId, ingredients, keyword, category),
            HouseholdId, cancellationToken);
        return Unwrap(result);
    }

    [McpServerTool(Name = "add_ingredient", Title = "Add an ingredient", Destructive = false, Idempotent = true)]
    [Description("Adds an ingredient that is not on offer right now (e.g. 'Kogt skinke', 'Icebergsalat'), so recipe " +
                 "lines and future offers match it; or adds keywords and exclusions to an ingredient that exists. " +
                 "Keywords are Danish words that mean it in offer headings and recipes ('iceberg', 'icebergsalat'); a " +
                 "keyword also matches as the last part of a compound word, so add exclusions for words that are " +
                 "something else ('skinke' to keep 'skinkeculotte' off beef culotte). Exclusions are checked only in " +
                 "the part of a heading that names the product (headings split at commas and 'eller'); when the " +
                 "product stands alone in a list of other things ('Coca Cola, Fanta, Squash, Sprite'), use " +
                 "offerExclusions, checked as whole words in the whole offer and its description ('pant' rules out " +
                 "drinks for the vegetable squash). Afterwards offers and the " +
                 "household's recipe lines without an ingredient are matched again; the result says how many. warnings " +
                 "name words that are now both a keyword and an exclusion; fix them with remove_ingredient_words. Look " +
                 "in list_ingredients first so you do not create a duplicate. Use map_offer instead when an offer is " +
                 "mapped wrong.")]
    public async Task<AddIngredient.Response> AddIngredientAsync(
        AddIngredient.Handler handler,
        [Description("Ingredient name in Danish, e.g. 'Kogt skinke'.")] string name,
        [Description("Danish category name: Frugt og grønt, Kød, fisk og fjerkræ, Mejeri, Kolonial, ... (an error lists them all).")] string category,
        [Description("Extra keywords; the name is always one.")] List<string>? keywords = null,
        [Description("Words that rule the ingredient out in the part of the heading that names it.")] List<string>? exclusions = null,
        [Description("Whole words that rule it out anywhere in the offer, description included, e.g. ['pant'].")] List<string>? offerExclusions = null,
        CancellationToken cancellationToken = default) =>
        Unwrap(await handler.HandleAsync(new AddIngredient.Command(name, category, keywords, exclusions, offerExclusions),
            HouseholdId, cancellationToken));

    [McpServerTool(Name = "list_ingredients", Title = "List ingredients", ReadOnly = true, Idempotent = true)]
    [Description("Lists the ingredients with their keywords, exclusions and offerExclusions, sorted by name. Each also " +
                 "says how many offers it has this week (offersThisWeek), how many of the household's recipe lines use " +
                 "it, how many active local offers are tied to it, and conflicts: words that are both a keyword and an " +
                 "exclusion (fix with remove_ingredient_words). Use it before add_ingredient so you do not create a " +
                 "duplicate ('Skæreost' next to 'Skiveost'); merge duplicates with merge_ingredient.")]
    public async Task<ListIngredients.Response> ListIngredientsAsync(
        ListIngredients.Handler handler,
        [Description("Fuzzy filter in Danish on the name and keywords, e.g. 'ost'. Leave empty for all.")] string? text = null,
        CancellationToken cancellationToken = default) =>
        Unwrap(await handler.HandleAsync(new ListIngredients.Query(text), HouseholdId, cancellationToken));

    [McpServerTool(Name = "remove_ingredient_words", Title = "Remove keywords or exclusions", Destructive = true, Idempotent = true)]
    [Description("Removes keywords, exclusions or offerExclusions from an ingredient (add_ingredient can only add), " +
                 "e.g. a word that is both a keyword and an exclusion. The last keyword cannot be removed. Afterwards " +
                 "offers and recipe lines are matched again. notFound lists words the ingredient did not have.")]
    public async Task<RemoveIngredientWords.Response> RemoveIngredientWordsAsync(
        RemoveIngredientWords.Handler handler,
        [Description("Ingredient name in Danish, as in list_ingredients.")] string name,
        [Description("Keywords to remove.")] List<string>? keywords = null,
        [Description("Exclusions to remove.")] List<string>? exclusions = null,
        [Description("Offer exclusions to remove.")] List<string>? offerExclusions = null,
        CancellationToken cancellationToken = default) =>
        Unwrap(await handler.HandleAsync(new RemoveIngredientWords.Command(name, keywords, exclusions, offerExclusions),
            HouseholdId, cancellationToken));

    [McpServerTool(Name = "merge_ingredient", Title = "Merge two ingredients", Destructive = true, Idempotent = false)]
    [Description("Merges a duplicate ingredient into another, e.g. from 'Skæreost' into 'Skiveost': keywords, " +
                 "exclusions, recipe lines, shopping list items, local offers and offer mappings move over, then 'from' " +
                 "is deleted. Where the target already has an active local offer in a store, the moved one is ended " +
                 "there. warnings name words that became both a keyword and an exclusion (fix with " +
                 "remove_ingredient_words). Prefer this over delete_ingredient for duplicates; check list_ingredients first.")]
    public async Task<MergeIngredient.Response> MergeIngredientAsync(
        MergeIngredient.Handler handler,
        [Description("The duplicate to remove, e.g. 'Skæreost'.")] string from,
        [Description("The ingredient to keep, e.g. 'Skiveost'.")] string into,
        CancellationToken cancellationToken = default) =>
        Unwrap(await handler.HandleAsync(new MergeIngredient.Command(from, into), HouseholdId, cancellationToken));

    [McpServerTool(Name = "delete_ingredient", Title = "Delete an ingredient", Destructive = true, Idempotent = true)]
    [Description("Deletes an ingredient. Recipe lines and shopping list items keep their text but lose the link; offers " +
                 "lose the ingredient. Refused while an active local offer uses it (end it with end_local_offer, or " +
                 "merge). For a duplicate use merge_ingredient instead, so nothing loses its link. Check list_ingredients " +
                 "first: it shows what uses the ingredient.")]
    public async Task<DeleteIngredient.Response> DeleteIngredientAsync(
        DeleteIngredient.Handler handler,
        [Description("Ingredient name in Danish, as in list_ingredients.")] string name,
        CancellationToken cancellationToken = default) =>
        Unwrap(await handler.HandleAsync(new DeleteIngredient.Command(name), HouseholdId, cancellationToken));

    [McpServerTool(Name = "reset_offer_mapping", Title = "Undo a mapping made by hand", Destructive = true, Idempotent = true)]
    [Description("Undoes map_offer for one offer: the matcher chooses its ingredients again, now and after every " +
                 "daily fetch. Keywords saved by map_offer stay; remove them with remove_ingredient_words. Local offers " +
                 "keep their fixed ingredient.")]
    public async Task<ResetOfferMapping.Response> ResetOfferMappingAsync(
        ResetOfferMapping.Handler handler,
        [Description("Offer id from search_offers.")] int offerId,
        CancellationToken cancellationToken = default) =>
        Unwrap(await handler.HandleAsync(offerId, cancellationToken));

    // Expected errors go back to Claude as a readable tool error.
    private static T Unwrap<T>(Result<T> result) =>
        result.IsSuccess ? result.Value! : throw new McpException(result.Error!.Message);
}
