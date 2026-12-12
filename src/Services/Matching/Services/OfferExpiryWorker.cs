using MassTransit;
using Microsoft.EntityFrameworkCore;
using ShipForMe.Contracts.Marketplace;
using ShipForMe.Contracts.Notifications;
using ShipForMe.Matching.Data;
using ShipForMe.Matching.Domain;

namespace ShipForMe.Matching.Services;

/// <summary>Expires negotiations nobody answered within 48 hours (each counter-offer restarts the clock).</summary>
public sealed class OfferExpiryWorker(IServiceScopeFactory scopes, TimeProvider clock, ILogger<OfferExpiryWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Yield();
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopes.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<MatchingDb>();
                var bus = scope.ServiceProvider.GetRequiredService<IPublishEndpoint>();
                var now = clock.GetUtcNow();

                var due = await db.Offers
                    .Where(o => o.Status == OfferStatus.Pending && o.ExpiresAt < now)
                    .OrderBy(o => o.ExpiresAt).Take(200).ToListAsync(stoppingToken);

                foreach (var offer in due)
                {
                    offer.Expire();
                    await bus.Publish(new OfferExpired(offer.Id, offer.TravelerId, offer.RequesterId), stoppingToken);
                    await bus.Publish(new NotificationRequested(offer.ProposedBy, "offer.expired",
                        new() { ["offerId"] = offer.Id.ToString() }), stoppingToken);
                }

                if (due.Count > 0)
                {
                    await db.SaveChangesAsync(stoppingToken);
                    logger.LogInformation("Expired {Count} offers", due.Count);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (DbUpdateConcurrencyException) { /* another replica handled them */ }
            catch (Exception ex) { logger.LogError(ex, "Offer expiry run failed"); }

            await Task.Delay(TimeSpan.FromMinutes(5), stoppingToken);
        }
    }
}
