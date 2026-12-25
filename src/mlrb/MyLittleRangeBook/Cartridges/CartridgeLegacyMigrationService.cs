using FluentResults;
using Fisher;
using Fisher.Linq;
using JasperFx.Events;
using MyLittleRangeBook.Models;

namespace MyLittleRangeBook.Cartridges
{
    public interface ICartridgeLegacyMigrationService
    {
        Task<Result<CartridgeLegacyMigrationResult>> MigrateAsync(CancellationToken cancellationToken = default);
    }

    public sealed record CartridgeLegacyMigrationResult(int ImportedCount, int AlreadyMigratedCount);

    public sealed class CartridgeLegacyMigrationService : ICartridgeLegacyMigrationService
    {
        readonly IDocumentSession _session;
        readonly ILogger _logger;

        public CartridgeLegacyMigrationService(IDocumentSession session, ILogger logger)
        {
            _session = session;
            _logger = logger;
        }

        public async Task<Result<CartridgeLegacyMigrationResult>> MigrateAsync(
            CancellationToken cancellationToken = default)
        {
            try
            {
                IReadOnlyList<Cartridge> cartridges = await _session.Query<Cartridge>()
                                                                   .ToListAsync(cancellationToken)
                                                                   .ConfigureAwait(false);
                if (cartridges.Any(cartridge => cartridge.Id == MlrbId.Empty))
                {
                    return Result.Fail("A legacy cartridge has no ID and cannot be safely migrated.");
                }

                List<Cartridge> toImport = [];
                int alreadyMigratedCount = 0;
                foreach (Cartridge cartridge in cartridges)
                {
                    IReadOnlyList<IEvent> events = await _session.Events.FetchStreamAsync(
                        cartridge.Id.ToGuid(),
                        token: cancellationToken).ConfigureAwait(false);
                    if (events.Count == 0)
                    {
                        toImport.Add(cartridge);
                    }
                    else if (events[0].Data is CartridgeImportedFromLegacy imported &&
                             MatchesLegacyImport(imported, cartridge))
                    {
                        alreadyMigratedCount++;
                    }
                    else
                    {
                        return Result.Fail(
                            $"Legacy cartridge '{cartridge.Id}' already has an event stream that was not created by this migration.");
                    }
                }

                if (toImport.Count > 0)
                {
                    Guid migrationId = Guid.CreateVersion7();
                    DateTimeOffset migratedUtc = DateTimeOffset.UtcNow;
                    foreach (Cartridge cartridge in toImport)
                    {
                        _session.Events.StartStream<CartridgeCatalogEntry>(
                            cartridge.Id.ToGuid(),
                            new CartridgeImportedFromLegacy(
                                cartridge.Name,
                                cartridge.CommonName,
                                cartridge.ProjectileDiameterMetric,
                                cartridge.ProjectileDiameterImperial,
                                cartridge.SuitableForRifle,
                                cartridge.SuitableForPistol,
                                cartridge.IsActive,
                                cartridge.Created,
                                cartridge.Modified,
                                migrationId,
                                migrationId,
                                migratedUtc));
                    }

                    await _session.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                }

                foreach (Cartridge cartridge in cartridges)
                {
                    CartridgeCatalogEntry? projection = await _session.LoadAsync<CartridgeCatalogEntry, MlrbId>(
                        cartridge.Id,
                        cancellationToken).ConfigureAwait(false);
                    CartridgeCatalogEntry? replayed = await _session.Events.AggregateStreamAsync<CartridgeCatalogEntry>(
                        cartridge.Id.ToGuid(),
                        token: cancellationToken).ConfigureAwait(false);
                    if (!MatchesProjection(projection, replayed))
                    {
                        return Result.Fail($"Cartridge '{cartridge.Id}' projection does not match replayed event history.");
                    }
                }

                return Result.Ok(new CartridgeLegacyMigrationResult(toImport.Count, alreadyMigratedCount));
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception exception)
            {
                _logger.Error(exception, "Failed to migrate legacy cartridge documents to event streams.");
                return Result.Fail(exception.Message);
            }
        }

        static bool MatchesLegacyImport(CartridgeImportedFromLegacy imported, Cartridge cartridge) =>
            imported.Name == cartridge.Name &&
            imported.CommonName == cartridge.CommonName &&
            imported.ProjectileDiameterMetric.Equals(cartridge.ProjectileDiameterMetric) &&
            imported.ProjectileDiameterImperial.Equals(cartridge.ProjectileDiameterImperial) &&
            imported.SuitableForRifle == cartridge.SuitableForRifle &&
            imported.SuitableForPistol == cartridge.SuitableForPistol &&
            imported.IsActive == cartridge.IsActive &&
            imported.Created == cartridge.Created &&
            imported.Modified == cartridge.Modified;

        static bool MatchesProjection(CartridgeCatalogEntry? projection, CartridgeCatalogEntry? replayed) =>
            projection is not null && replayed is not null &&
            projection.Id == replayed.Id &&
            projection.Name == replayed.Name &&
            projection.CommonName == replayed.CommonName &&
            projection.ProjectileDiameter == replayed.ProjectileDiameter &&
            projection.LegacyProjectileDiameterMetric.Equals(replayed.LegacyProjectileDiameterMetric) &&
            projection.LegacyProjectileDiameterImperial.Equals(replayed.LegacyProjectileDiameterImperial) &&
            projection.UseTags.SequenceEqual(replayed.UseTags) &&
            projection.UserAliases.SequenceEqual(replayed.UserAliases) &&
            projection.Created == replayed.Created &&
            projection.Modified == replayed.Modified &&
            projection.CorrelationId == replayed.CorrelationId &&
            projection.CausationId == replayed.CausationId &&
            projection.IsUserCreated == replayed.IsUserCreated &&
            projection.IsActive == replayed.IsActive &&
            projection.LegacySuitableForRifle == replayed.LegacySuitableForRifle &&
            projection.LegacySuitableForPistol == replayed.LegacySuitableForPistol;
    }
}