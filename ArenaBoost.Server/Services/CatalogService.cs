using ArenaBoost.Server.Data;
using ArenaBoost.Server.Models;
using Microsoft.EntityFrameworkCore;

namespace ArenaBoost.Server.Services;

// the only class that reads and writes the services table
public class CatalogService(AppDbContext db)
{
    // what customers can order: retired kinds stay off even if a row is still active, and custom work is opened by admins
    public Task<List<BoostService>> GetActive() =>
        db.Services.AsNoTracking()
            .Where(s => s.IsActive && (s.Kind == ServiceKind.Hourly || s.Kind == ServiceKind.VodReview))
            .OrderBy(s => s.Game).ThenBy(s => s.Name)
            .ToListAsync();

    public Task<BoostService?> Get(long id) =>
        db.Services.AsNoTracking().FirstOrDefaultAsync(s => s.Id == id);

    // every service, inactive ones included, for the admin area
    public Task<List<BoostService>> GetAll() =>
        db.Services.AsNoTracking()
            .OrderByDescending(s => s.IsActive).ThenBy(s => s.Game).ThenBy(s => s.Name)
            .ToListAsync();

    public async Task<BoostService> Create(ServiceInput input)
    {
        Validate(input);
        var service = new BoostService { CreatedAt = DateTimeOffset.UtcNow };
        Apply(service, input);
        db.Services.Add(service);
        await db.SaveChangesAsync();
        return service;
    }

    // returns null when there is no such service
    public async Task<BoostService?> Update(long id, ServiceInput input)
    {
        Validate(input);
        var service = await db.Services.FirstOrDefaultAsync(s => s.Id == id);
        if (service is null) return null;
        if (service.Kind == ServiceKind.Custom)
            throw new OrderValidationException("The custom service can't be edited. Its title, description and price are set on each ticket.");
        // turning one into an hourly service would put its old name and unpaid tickets back on sale
        if (ServiceKinds.IsRetired(service.Kind) && input.Kind != service.Kind)
            throw new OrderValidationException("This service is no longer sold and can't be changed into another kind. Add a new service instead.");
        Apply(service, input);
        await db.SaveChangesAsync();
        return service;
    }

    private static void Validate(ServiceInput input)
    {
        if (input.Kind == ServiceKind.Custom)
            throw new OrderValidationException("Custom work isn't a listed service. Open a custom ticket for the customer instead.");
        if (input.IsActive && ServiceKinds.IsRetired(input.Kind))
            throw new OrderValidationException("Guaranteed-rating, pilot and title services are no longer sold, so they can't be put on sale.");
        if (!ServiceKinds.IsRetired(input.Kind) && SalesWording.Problem(input.Name, input.Description) is { } wording)
            throw new OrderValidationException(wording);
        if (input.Kind is ServiceKind.Pilot or ServiceKind.Title)
        {
            // one fixed price for the title; ratings don't apply
            if (input.FixedPrice < 1)
                throw new OrderValidationException("Pilot and title services need a price of at least $1.");
            return;
        }
        if (input.Kind is ServiceKind.Hourly or ServiceKind.VodReview && input.PricePerHour <= 0)
            throw new OrderValidationException("Hourly and VOD review services need a price per hour.");
        if (input.Kind == ServiceKind.VodReview) return;
        if (input.Kind == ServiceKind.GuaranteedRating)
        {
            if (RatingPricing.Problem(input.RatingBrackets) is { } problem) throw new OrderValidationException(problem);
            return;
        }
        if (input.HighRating is null != input.HighRatingPricePerHour is null)
            throw new OrderValidationException("Set both the higher rating and its price per hour, or leave both empty.");
        if (input.MaxRating <= input.MinRating)
            throw new OrderValidationException("Max rating must be higher than min rating.");
    }

    private static void Apply(BoostService s, ServiceInput input)
    {
        s.Game = input.Game.Trim();
        s.Name = input.Name.Trim();
        s.Description = input.Description.Trim();
        s.Kind = input.Kind;
        var guaranteed = input.Kind == ServiceKind.GuaranteedRating;
        s.RatingBrackets = guaranteed
            ? input.RatingBrackets.Select(b => new RatingBracket { From = b.From, To = b.To, PricePerPoint = b.PricePerPoint, GuaranteedHours = b.GuaranteedHours }).ToList()
            : [];
        // a guaranteed-rating service covers exactly its brackets
        s.MinRating = guaranteed ? s.RatingBrackets[0].From : input.MinRating;
        s.MaxRating = guaranteed ? s.RatingBrackets[^1].To : input.MaxRating;
        s.PricePerHour = input.PricePerHour;
        var hourly = input.Kind == ServiceKind.Hourly;
        s.HighRating = hourly ? input.HighRating : null;
        s.HighRatingPricePerHour = hourly ? input.HighRatingPricePerHour : null;
        s.FixedPrice = input.FixedPrice;
        s.IsActive = input.IsActive;
    }
}
