using System.Collections.Immutable;

namespace MyLittleRangeBook.Cartridges
{
    public readonly record struct CartridgeCreated(
        string Name,
        string? CommonName,
        CartridgeProjectileDiameter? ProjectileDiameter,
        ImmutableArray<CartridgeUseType> UseTags,
        Guid CorrelationId,
        Guid CausationId,
        DateTimeOffset OccurredUtc);

    public readonly record struct CartridgeCorrected(
        string Name,
        string? CommonName,
        CartridgeProjectileDiameter? ProjectileDiameter,
        ImmutableArray<CartridgeUseType> UseTags,
        Guid CorrelationId,
        Guid CausationId,
        DateTimeOffset OccurredUtc);

    public readonly record struct CartridgeImportedFromLegacy(
        string? Name,
        string? CommonName,
        double ProjectileDiameterMetric,
        double ProjectileDiameterImperial,
        bool SuitableForRifle,
        bool SuitableForPistol,
        bool IsActive,
        DateTimeOffset Created,
        DateTimeOffset Modified,
        Guid CorrelationId,
        Guid CausationId,
        DateTimeOffset OccurredUtc);

    public readonly record struct CartridgeAliasAdded(
        CartridgeAlias Alias,
        Guid CorrelationId,
        Guid CausationId,
        DateTimeOffset OccurredUtc);

    public readonly record struct CartridgeAliasRemoved(
        CartridgeAlias Alias,
        Guid CorrelationId,
        Guid CausationId,
        DateTimeOffset OccurredUtc);

    public readonly record struct CartridgeRetired(
        Guid CorrelationId,
        Guid CausationId,
        DateTimeOffset OccurredUtc);

    public readonly record struct CartridgeRestored(
        Guid CorrelationId,
        Guid CausationId,
        DateTimeOffset OccurredUtc);
}