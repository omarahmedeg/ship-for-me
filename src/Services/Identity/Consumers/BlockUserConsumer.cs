using MassTransit;
using ShipForMe.Contracts.Identity;
using ShipForMe.Identity.Services;

namespace ShipForMe.Identity.Consumers;

/// <summary>Executes block decisions made by the Fraud service.</summary>
public sealed class BlockUserConsumer(ModerationService moderation) : IConsumer<BlockUserCommand>
{
    public Task Consume(ConsumeContext<BlockUserCommand> context) =>
        moderation.BlockAsync(context.Message.UserId, context.Message.Reason, null, context.Message.Source, context.CancellationToken);
}
