using System.Text.Json.Serialization;
using MyLittleRangeBook.Models;

namespace MyLittleRangeBook.Cartridges
{
    public sealed record CartridgeReferenceCatalog
    {
        public int Version { get; init; }
        public IReadOnlyList<CartridgeReferenceEntry> Entries { get; init; } = [];

        public void Validate()
        {
            if (Version < 1)
            {
                throw new InvalidDataException("The cartridge reference catalog version must be positive.");
            }

            if (Entries is null)
            {
                throw new InvalidDataException("The cartridge reference catalog entries are missing.");
            }

            HashSet<MlrbId> ids = [];
            foreach (CartridgeReferenceEntry entry in Entries)
            {
                if (entry is null)
                {
                    throw new InvalidDataException("The cartridge reference catalog contains a missing entry.");
                }

                if (entry.Id == MlrbId.Empty || !ids.Add(entry.Id))
                {
                    throw new InvalidDataException("Cartridge reference entries must have unique, non-empty IDs.");
                }

                if (entry.Sources is null || entry.Sources.Count == 0)
                {
                    throw new InvalidDataException($"Cartridge reference entry '{entry.Id}' must have a source.");
                }

                HashSet<CartridgeReferenceSource> sources = [];
                foreach (CartridgeSourceDesignation source in entry.Sources)
                {
                    if (source is null)
                    {
                        throw new InvalidDataException($"Cartridge reference entry '{entry.Id}' has a missing source.");
                    }

                    if (!sources.Add(source.Source))
                    {
                        throw new InvalidDataException(
                            $"Cartridge reference entry '{entry.Id}' contains more than one revision for {source.Source}.");
                    }

                    bool hasValidSourceUrl = source.SourceUrl is not null &&
                                             Uri.TryCreate(source.SourceUrl, UriKind.Absolute, out _);
                    bool hasValidStatusAndUrl = source.Source switch
                    {
                        CartridgeReferenceSource.UserProvided =>
                            source.Status == CartridgeSourceStatus.Unverified &&
                            (source.SourceUrl is null || hasValidSourceUrl),
                        CartridgeReferenceSource.Saami or CartridgeReferenceSource.Cip =>
                            source.Status != CartridgeSourceStatus.Unverified && hasValidSourceUrl,
                        _ => false,
                    };

                    if (!Enum.IsDefined(source.Source) || !Enum.IsDefined(source.Status) ||
                        string.IsNullOrWhiteSpace(source.Designation) || string.IsNullOrWhiteSpace(source.Revision) ||
                        !hasValidStatusAndUrl)
                    {
                        throw new InvalidDataException(
                            $"Cartridge reference entry '{entry.Id}' has incomplete source provenance.");
                    }

                    if (source.ProjectileDiameter is { } diameter &&
                        (diameter.Value <= 0 || !Enum.IsDefined(diameter.Unit)))
                    {
                        throw new InvalidDataException(
                            $"Cartridge reference entry '{entry.Id}' has an invalid projectile diameter.");
                    }
                }

                if (entry.Aliases is null || entry.UseTags is null)
                {
                    throw new InvalidDataException($"Cartridge reference entry '{entry.Id}' has missing names or use tags.");
                }

                foreach (CartridgeAlias alias in entry.Aliases)
                {
                    if (alias is null || string.IsNullOrWhiteSpace(alias.Name) || !Enum.IsDefined(alias.Kind) ||
                        alias.Source is { } source && !Enum.IsDefined(source))
                    {
                        throw new InvalidDataException($"Cartridge reference entry '{entry.Id}' has an invalid alias.");
                    }

                    if (alias.Kind == CartridgeAliasKind.Historical &&
                        (alias.Source is null || string.IsNullOrWhiteSpace(alias.SourceRevision)))
                    {
                        throw new InvalidDataException(
                            $"Historical aliases on '{entry.Id}' must retain their source and revision.");
                    }

                    if ((alias.Source is null) != string.IsNullOrWhiteSpace(alias.SourceRevision))
                    {
                        throw new InvalidDataException(
                            $"Aliases on '{entry.Id}' must provide both source and revision provenance or neither.");
                    }
                }

                if (entry.UseTags.Any(tag => !Enum.IsDefined(tag)) || entry.UseTags.Distinct().Count() != entry.UseTags.Count)
                {
                    throw new InvalidDataException($"Cartridge reference entry '{entry.Id}' has invalid use tags.");
                }
            }
        }
    }

    public sealed record CartridgeReferenceEntry
    {
        public MlrbId Id { get; init; }
        public IReadOnlyList<CartridgeSourceDesignation> Sources { get; init; } = [];
        public IReadOnlyList<CartridgeAlias> Aliases { get; init; } = [];
        public IReadOnlyList<CartridgeUseType> UseTags { get; init; } = [];

        [JsonIgnore]
        public string DisplayName =>
            Sources.FirstOrDefault(source => source.Source == CartridgeReferenceSource.Saami &&
                                              !string.IsNullOrWhiteSpace(source.FullName))?.FullName ??
            Sources.FirstOrDefault(source => source.Source == CartridgeReferenceSource.Cip &&
                                              !string.IsNullOrWhiteSpace(source.Designation))?.Designation ??
            Sources.FirstOrDefault(source => source.Source == CartridgeReferenceSource.Saami &&
                                              !string.IsNullOrWhiteSpace(source.Designation))?.Designation ??
            Sources.FirstOrDefault(source => source.Source == CartridgeReferenceSource.UserProvided &&
                                              !string.IsNullOrWhiteSpace(source.Designation))?.Designation ??
            Aliases.FirstOrDefault(alias => !string.IsNullOrWhiteSpace(alias.Name))?.Name ?? string.Empty;
    }

    public sealed record CartridgeSourceDesignation
    {
        public CartridgeReferenceSource Source { get; init; }
        public required string Designation { get; init; }
        public string? FullName { get; init; }
        public required string Revision { get; init; }
        public string? SourceUrl { get; init; }
        public CartridgeSourceStatus Status { get; init; }
        public string? TechnicalClass { get; init; }
        public CartridgeProjectileDiameter? ProjectileDiameter { get; init; }
    }

    public sealed record CartridgeProjectileDiameter
    {
        public decimal Value { get; init; }
        public CartridgeDiameterUnit Unit { get; init; }
    }

    public sealed record CartridgeAlias
    {
        public required string Name { get; init; }
        public CartridgeAliasKind Kind { get; init; }
        public CartridgeReferenceSource? Source { get; init; }
        public string? SourceRevision { get; init; }
    }

    [JsonConverter(typeof(JsonStringEnumConverter<CartridgeReferenceSource>))]
    public enum CartridgeReferenceSource
    {
        Saami,
        Cip,
        UserProvided,
    }

    [JsonConverter(typeof(JsonStringEnumConverter<CartridgeSourceStatus>))]
    public enum CartridgeSourceStatus
    {
        Current,
        Historical,
        Unverified,
    }

    [JsonConverter(typeof(JsonStringEnumConverter<CartridgeAliasKind>))]
    public enum CartridgeAliasKind
    {
        Official,
        Abbreviation,
        Historical,
        Common,
        User,
    }

    [JsonConverter(typeof(JsonStringEnumConverter<CartridgeUseType>))]
    public enum CartridgeUseType
    {
        Handgun,
        Rifle,
        Shotgun,
    }

    [JsonConverter(typeof(JsonStringEnumConverter<CartridgeDiameterUnit>))]
    public enum CartridgeDiameterUnit
    {
        Millimeter,
        Inch,
    }
}