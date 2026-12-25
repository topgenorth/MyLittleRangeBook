using JasperFx;
using MyLittleRangeBook.Models;

namespace MyLittleRangeBook.Cartridges
{
    public class CartridgeCatalogEntry
    {
        [Identity]
        public MlrbId Id { get; set; } = MlrbId.Empty;
        public string? Name { get; set; }
        public string? CommonName { get; set; }
        public CartridgeProjectileDiameter? ProjectileDiameter { get; set; }
        public double LegacyProjectileDiameterMetric { get; set; }
        public double LegacyProjectileDiameterImperial { get; set; }
        public List<CartridgeUseType> UseTags { get; set; } = [];
        public List<CartridgeAlias> UserAliases { get; set; } = [];
        public DateTimeOffset Created { get; set; }
        public DateTimeOffset Modified { get; set; }
        public Guid CorrelationId { get; set; } = Guid.Empty;
        public Guid CausationId { get; set; } = Guid.Empty;
        public bool IsUserCreated { get; set; }
        public bool IsActive { get; set; } = true;
        public bool LegacySuitableForRifle { get; set; }
        public bool LegacySuitableForPistol { get; set; }

        public void Apply(CartridgeAliasAdded e)
        {
            if (!UserAliases.Contains(e.Alias))
            {
                UserAliases.Add(e.Alias);
            }

            ApplyEventMetadata(e.CorrelationId, e.CausationId, e.OccurredUtc);
        }

        public void Apply(CartridgeAliasRemoved e)
        {
            UserAliases.Remove(e.Alias);
            ApplyEventMetadata(e.CorrelationId, e.CausationId, e.OccurredUtc);
        }

        public void Apply(CartridgeCreated e)
        {
            IsUserCreated = true;
            IsActive = true;
            ApplyDetails(e.Name, e.CommonName, e.ProjectileDiameter, e.UseTags);
            Created = e.OccurredUtc;
            ApplyEventMetadata(e.CorrelationId, e.CausationId, e.OccurredUtc);
        }

        public void Apply(CartridgeImportedFromLegacy e)
        {
            Name = e.Name;
            CommonName = e.CommonName;
            ProjectileDiameter = null;
            LegacyProjectileDiameterMetric = e.ProjectileDiameterMetric;
            LegacyProjectileDiameterImperial = e.ProjectileDiameterImperial;
            LegacySuitableForRifle = e.SuitableForRifle;
            LegacySuitableForPistol = e.SuitableForPistol;
            UseTags = [];
            if (e.SuitableForPistol)
            {
                UseTags.Add(CartridgeUseType.Handgun);
            }

            if (e.SuitableForRifle)
            {
                UseTags.Add(CartridgeUseType.Rifle);
            }

            UserAliases = [];
            IsUserCreated = true;
            IsActive = e.IsActive;
            Created = e.Created;
            Modified = e.Modified;
            CorrelationId = e.CorrelationId;
            CausationId = e.CausationId;
        }

        public void Apply(CartridgeCorrected e)
        {
            ApplyDetails(e.Name, e.CommonName, e.ProjectileDiameter, e.UseTags);
            ApplyEventMetadata(e.CorrelationId, e.CausationId, e.OccurredUtc);
        }

        public void Apply(CartridgeRetired e)
        {
            IsActive = false;
            ApplyEventMetadata(e.CorrelationId, e.CausationId, e.OccurredUtc);
        }

        public void Apply(CartridgeRestored e)
        {
            IsActive = true;
            ApplyEventMetadata(e.CorrelationId, e.CausationId, e.OccurredUtc);
        }

        void ApplyDetails(string name,
                          string? commonName,
                          CartridgeProjectileDiameter? projectileDiameter,
                          IReadOnlyList<CartridgeUseType> useTags)
        {
            Name = name.Trim();
            CommonName = commonName;
            ProjectileDiameter = projectileDiameter;
            UseTags = useTags.ToList();
        }

        void ApplyEventMetadata(Guid correlationId, Guid causationId, DateTimeOffset occurredUtc)
        {
            if (Created == default)
            {
                Created = occurredUtc;
            }

            Modified = occurredUtc;
            CorrelationId = correlationId;
            CausationId = causationId;
        }
    }
}