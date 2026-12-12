using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ShipForMe.AdminBff.Data;
using ShipForMe.AdminBff.Domain;
using ShipForMe.BuildingBlocks.Messaging;
using ShipForMe.Contracts.Streams;

namespace ShipForMe.AdminBff.Services;

/// <summary>Stores every audit event once (the event id is the primary key, so redelivery is harmless).</summary>
public sealed class AuditStreamHandler(AdminDb db) : IStreamHandler<AuditEvent>
{
    public async Task HandleAsync(AuditEvent e, string key, CancellationToken ct)
    {
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO audit_log ("Id","Service","ActorId","ActorRole","Action","EntityType","EntityId","DataJson","At")
            VALUES ({e.Id},{e.Service},{e.ActorId},{e.ActorRole},{e.Action},{e.EntityType},{e.EntityId},{e.Data}::jsonb,{e.At})
            ON CONFLICT ("Id") DO NOTHING
            """, ct);
    }
}

/// <summary>Rolls analytics events up into per-day counters with an atomic upsert.</summary>
public sealed class AnalyticsStreamHandler(AdminDb db) : IStreamHandler<AnalyticsEvent>
{
    public async Task HandleAsync(AnalyticsEvent e, string key, CancellationToken ct)
    {
        var day = DateOnly.FromDateTime(e.At.UtcDateTime);
        var currency = e.Currency ?? "";
        var amount = e.Amount ?? 0m;
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO daily_metrics ("Day","Name","Currency","Count","Amount")
            VALUES ({day},{e.Name},{currency},1,{amount})
            ON CONFLICT ("Day","Name","Currency") DO UPDATE
            SET "Count" = daily_metrics."Count" + 1, "Amount" = daily_metrics."Amount" + EXCLUDED."Amount"
            """, ct);
    }
}
