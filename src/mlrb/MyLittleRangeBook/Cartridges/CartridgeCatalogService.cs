using System.Collections.Immutable;
using FluentResults;
using Fisher;
using Fisher.Linq;
using JasperFx.Events;
using MyLittleRangeBook.Models;

namespace MyLittleRangeBook.Cartridges
{
    public sealed record CartridgeCatalogItem(
        MlrbId Id,
        string Name,
        string? CommonName,
        IReadOnlyList<CartridgeSourceDesignation> Sources,
        IReadOnlyList<CartridgeAlias> Aliases,
        IReadOnlyList<CartridgeUseType> UseTags,
        CartridgeProjectileDiameter? UserProjectileDiameter,
        double LegacyProjectileDiameterMetric,
        double LegacyProjectileDiameterImperial,
        bool IsBundled,
        bool IsUserCreated,
        bool IsActive);

    public interface ICartridgeCatalogService
    {
        Task<Result<IReadOnlyList<CartridgeCatalogItem>>> GetAllAsync(bool includeRetired = false,
                                                                       CancellationToken cancellationToken = default);

        Task<Result<IReadOnlyList<CartridgeCatalogItem>>> FindPossibleDuplicatesAsync(
            string name, CancellationToken cancellationToken = default);

        Task<Result<MlrbId>> AddCustomAsync(string? name,
                                          string? commonName,
                                          decimal? diameterValue,
                                          CartridgeDiameterUnit? diameterUnit,
                                          IReadOnlyList<CartridgeUseType> useTags,
                                          bool confirmDistinct,
                                          CancellationToken cancellationToken = default);

        Task<Result> CorrectCustomAsync(MlrbId cartridgeId,
                                        string? name,
                                        string? commonName,
                                        decimal? diameterValue,
                                        CartridgeDiameterUnit? diameterUnit,
                                        IReadOnlyList<CartridgeUseType> useTags,
                                        bool confirmDistinct,
                                        bool clearDiameter = false,
                                        bool replaceUseTags = false,
                                        CancellationToken cancellationToken = default);

        Task<Result> RetireAsync(MlrbId cartridgeId, CancellationToken cancellationToken = default);
        Task<Result> RestoreAsync(MlrbId cartridgeId, CancellationToken cancellationToken = default);
        Task<Result> AddAliasAsync(MlrbId cartridgeId, string? alias, CancellationToken cancellationToken = default);
        Task<Result> RemoveAliasAsync(MlrbId cartridgeId, string? alias, CancellationToken cancellationToken = default);
    }

    public sealed class CartridgeCatalogService : ICartridgeCatalogService
    {
        readonly IDocumentSession _documentSession;
        readonly IQuerySession _querySession;
        readonly ICartridgeLegacyMigrationService _legacyMigrationService;
        readonly ICartridgeReferenceCatalogProvider _referenceCatalogProvider;
        readonly ILogger _logger;

        public CartridgeCatalogService(IDocumentSession documentSession,
                                       IQuerySession querySession,
                                       ICartridgeLegacyMigrationService legacyMigrationService,
                                       ICartridgeReferenceCatalogProvider referenceCatalogProvider,
                                       ILogger logger)
        {
            _documentSession = documentSession;
            _querySession = querySession;
            _legacyMigrationService = legacyMigrationService;
            _referenceCatalogProvider = referenceCatalogProvider;
            _logger = logger;
        }

        public async Task<Result<IReadOnlyList<CartridgeCatalogItem>>> GetAllAsync(
            bool includeRetired = false,
            CancellationToken cancellationToken = default)
        {
            Result<CatalogData> loaded = await LoadCatalogDataAsync(cancellationToken).ConfigureAwait(false);
            if (loaded.IsFailed)
            {
                return Result.Fail<IReadOnlyList<CartridgeCatalogItem>>(ErrorsToMessage(loaded.Errors));
            }

            IReadOnlyList<CartridgeCatalogItem> items = loaded.Value.Items
                                                                   .Where(item => item.IsBundled || includeRetired || item.IsActive)
                                                                   .OrderBy(item => item.Name, StringComparer.OrdinalIgnoreCase)
                                                                   .ThenBy(item => item.Id)
                                                                   .ToArray();
            return Result.Ok(items);
        }

        public async Task<Result<IReadOnlyList<CartridgeCatalogItem>>> FindPossibleDuplicatesAsync(
            string name,
            CancellationToken cancellationToken = default)
        {
            Result<CatalogData> loaded = await LoadCatalogDataAsync(cancellationToken).ConfigureAwait(false);
            if (loaded.IsFailed)
            {
                return Result.Fail<IReadOnlyList<CartridgeCatalogItem>>(ErrorsToMessage(loaded.Errors));
            }

            IReadOnlyList<CartridgeCatalogItem> matches = FindMatches(name, loaded.Value.Items);
            return Result.Ok(matches);
        }

        public async Task<Result<MlrbId>> AddCustomAsync(string? name,
                                                       string? commonName,
                                                       decimal? diameterValue,
                                                       CartridgeDiameterUnit? diameterUnit,
                                                       IReadOnlyList<CartridgeUseType> useTags,
                                                       bool confirmDistinct,
                                                       CancellationToken cancellationToken = default)
        {
            Result<string> validName = ValidateName(name);
            if (validName.IsFailed)
            {
                return Result.Fail<MlrbId>(ErrorsToMessage(validName.Errors));
            }

            Result<CartridgeProjectileDiameter?> diameter = ValidateDiameter(diameterValue, diameterUnit);
            if (diameter.IsFailed)
            {
                return Result.Fail<MlrbId>(ErrorsToMessage(diameter.Errors));
            }

            Result useTagsResult = ValidateUseTags(useTags);
            if (useTagsResult.IsFailed)
            {
                return Result.Fail<MlrbId>(ErrorsToMessage(useTagsResult.Errors));
            }

            Result<CatalogData> loaded = await LoadCatalogDataAsync(cancellationToken).ConfigureAwait(false);
            if (loaded.IsFailed)
            {
                return Result.Fail<MlrbId>(ErrorsToMessage(loaded.Errors));
            }

            IReadOnlyList<CartridgeCatalogItem> possibleMatches = FindMatches(validName.Value, loaded.Value.Items);
            if (possibleMatches.Count > 0 && !confirmDistinct)
            {
                return Result.Fail<MlrbId>(PossibleMatchesMessage(possibleMatches));
            }

            MlrbId id;
            do
            {
                id = new MlrbId();
            } while (loaded.Value.Items.Any(item => item.Id == id));

            Guid commandId = Guid.CreateVersion7();
            CartridgeCreated created = new(validName.Value,
                                           CleanOptionalName(commonName),
                                           diameter.Value,
                                           useTags.ToImmutableArray(),
                                           commandId,
                                           commandId,
                                           DateTimeOffset.UtcNow);
            try
            {
                _documentSession.Events.StartStream<CartridgeCatalogEntry>(id.ToGuid(), created);
                await _documentSession.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                return Result.Ok(id);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception exception)
            {
                _logger.Error(exception, "Failed to create custom cartridge {CartridgeId}.", id);
                return Result.Fail<MlrbId>(exception.Message);
            }
        }

        public async Task<Result> CorrectCustomAsync(MlrbId cartridgeId,
                                                     string? name,
                                                     string? commonName,
                                                     decimal? diameterValue,
                                                     CartridgeDiameterUnit? diameterUnit,
                                                     IReadOnlyList<CartridgeUseType> useTags,
                                                     bool confirmDistinct,
                                                     bool clearDiameter = false,
                                                     bool replaceUseTags = false,
                                                     CancellationToken cancellationToken = default)
        {
            Result<string> validName = ValidateName(name);
            if (validName.IsFailed)
            {
                return Result.Fail(ErrorsToMessage(validName.Errors));
            }

            Result<CartridgeProjectileDiameter?> diameter = ValidateDiameter(diameterValue, diameterUnit);
            if (diameter.IsFailed)
            {
                return Result.Fail(ErrorsToMessage(diameter.Errors));
            }

            Result useTagsResult = ValidateUseTags(useTags);
            if (useTagsResult.IsFailed)
            {
                return useTagsResult;
            }

            Result<CatalogData> loaded = await LoadCatalogDataAsync(cancellationToken).ConfigureAwait(false);
            if (loaded.IsFailed)
            {
                return Result.Fail(ErrorsToMessage(loaded.Errors));
            }

            CartridgeCatalogItem? item = loaded.Value.Items.SingleOrDefault(candidate => candidate.Id == cartridgeId);
            if (item is null || !item.IsUserCreated)
            {
                return Result.Fail("Only a user-created cartridge can be corrected.");
            }

            if (clearDiameter && diameter.Value is not null)
            {
                return Result.Fail("A corrected diameter cannot be supplied while also clearing it.");
            }

            IReadOnlyList<CartridgeCatalogItem> possibleMatches = FindMatches(validName.Value, loaded.Value.Items)
                .Where(candidate => candidate.Id != cartridgeId)
                .ToArray();
            if (possibleMatches.Count > 0 && !confirmDistinct)
            {
                return Result.Fail(PossibleMatchesMessage(possibleMatches));
            }

            Guid commandId = Guid.CreateVersion7();
            string? correctedCommonName = commonName is null ? item.CommonName : CleanOptionalName(commonName);
            CartridgeProjectileDiameter? correctedDiameter = diameter.Value ??
                                                              (clearDiameter ? null : item.UserProjectileDiameter);
            IReadOnlyList<CartridgeUseType> correctedUseTags = useTags.Count > 0 || replaceUseTags
                ? useTags
                : item.UseTags;
            CartridgeCorrected corrected = new(validName.Value,
                                                correctedCommonName,
                                                correctedDiameter,
                                                correctedUseTags.ToImmutableArray(),
                                                commandId,
                                                commandId,
                                                DateTimeOffset.UtcNow);
            return await AppendToExistingStreamAsync(cartridgeId, corrected, cancellationToken).ConfigureAwait(false);
        }

        public async Task<Result> RetireAsync(MlrbId cartridgeId, CancellationToken cancellationToken = default)
        {
            Result<CatalogData> loaded = await LoadCatalogDataAsync(cancellationToken).ConfigureAwait(false);
            if (loaded.IsFailed)
            {
                return Result.Fail(ErrorsToMessage(loaded.Errors));
            }

            CartridgeCatalogItem? item = loaded.Value.Items.SingleOrDefault(candidate => candidate.Id == cartridgeId);
            if (item is null || !item.IsUserCreated)
            {
                return Result.Fail("Only a user-created cartridge can be retired.");
            }

            if (!item.IsActive)
            {
                return Result.Fail("The cartridge is already retired.");
            }

            Guid commandId = Guid.CreateVersion7();
            return await AppendToExistingStreamAsync(
                cartridgeId,
                new CartridgeRetired(commandId, commandId, DateTimeOffset.UtcNow),
                cancellationToken).ConfigureAwait(false);
        }

        public async Task<Result> RestoreAsync(MlrbId cartridgeId, CancellationToken cancellationToken = default)
        {
            Result<CatalogData> loaded = await LoadCatalogDataAsync(cancellationToken).ConfigureAwait(false);
            if (loaded.IsFailed)
            {
                return Result.Fail(ErrorsToMessage(loaded.Errors));
            }

            CartridgeCatalogItem? item = loaded.Value.Items.SingleOrDefault(candidate => candidate.Id == cartridgeId);
            if (item is null || !item.IsUserCreated)
            {
                return Result.Fail("Only a user-created cartridge can be restored.");
            }

            if (item.IsActive)
            {
                return Result.Fail("The cartridge is already active.");
            }

            Guid commandId = Guid.CreateVersion7();
            return await AppendToExistingStreamAsync(
                cartridgeId,
                new CartridgeRestored(commandId, commandId, DateTimeOffset.UtcNow),
                cancellationToken).ConfigureAwait(false);
        }

        public async Task<Result> AddAliasAsync(MlrbId cartridgeId,
                                                string? alias,
                                                CancellationToken cancellationToken = default)
        {
            Result<string> validAlias = ValidateName(alias);
            if (validAlias.IsFailed)
            {
                return Result.Fail(ErrorsToMessage(validAlias.Errors));
            }

            Result<CatalogData> loaded = await LoadCatalogDataAsync(cancellationToken).ConfigureAwait(false);
            if (loaded.IsFailed)
            {
                return Result.Fail(ErrorsToMessage(loaded.Errors));
            }

            CartridgeCatalogItem? item = loaded.Value.Items.SingleOrDefault(candidate => candidate.Id == cartridgeId);
            if (item is null)
            {
                return Result.Fail("The cartridge ID is not in the combined catalog.");
            }

            if (item.SearchNames().Any(existing => NormalizeName(existing) == NormalizeName(validAlias.Value)))
            {
                return Result.Fail("That name is already associated with this cartridge.");
            }

            Guid commandId = Guid.CreateVersion7();
            CartridgeAlias userAlias = new() { Name = validAlias.Value, Kind = CartridgeAliasKind.User };
            CartridgeAliasAdded aliasAdded = new(userAlias, commandId, commandId, DateTimeOffset.UtcNow);
            return await AppendOrStartAliasStreamAsync(cartridgeId, aliasAdded, cancellationToken).ConfigureAwait(false);
        }

        public async Task<Result> RemoveAliasAsync(MlrbId cartridgeId,
                                                   string? alias,
                                                   CancellationToken cancellationToken = default)
        {
            Result<string> validAlias = ValidateName(alias);
            if (validAlias.IsFailed)
            {
                return Result.Fail(ErrorsToMessage(validAlias.Errors));
            }

            Result<CatalogData> loaded = await LoadCatalogDataAsync(cancellationToken).ConfigureAwait(false);
            if (loaded.IsFailed)
            {
                return Result.Fail(ErrorsToMessage(loaded.Errors));
            }

            CartridgeCatalogItem? item = loaded.Value.Items.SingleOrDefault(candidate => candidate.Id == cartridgeId);
            CartridgeAlias? userAlias = item?.Aliases.FirstOrDefault(existing =>
                existing.Kind == CartridgeAliasKind.User && NormalizeName(existing.Name) == NormalizeName(validAlias.Value));
            if (userAlias is null)
            {
                return Result.Fail("No matching user-added alias exists for that cartridge.");
            }

            Guid commandId = Guid.CreateVersion7();
            CartridgeAliasRemoved aliasRemoved = new(userAlias, commandId, commandId, DateTimeOffset.UtcNow);
            return await AppendToExistingStreamAsync(cartridgeId, aliasRemoved, cancellationToken).ConfigureAwait(false);
        }

        async Task<Result<CatalogData>> LoadCatalogDataAsync(CancellationToken cancellationToken)
        {
            try
            {
                Result<CartridgeLegacyMigrationResult> migration =
                    await _legacyMigrationService.MigrateAsync(cancellationToken).ConfigureAwait(false);
                if (migration.IsFailed)
                {
                    return Result.Fail<CatalogData>(ErrorsToMessage(migration.Errors));
                }

                CartridgeReferenceCatalog referenceCatalog = await _referenceCatalogProvider.LoadAsync(cancellationToken)
                                                                                 .ConfigureAwait(false);
                IReadOnlyList<CartridgeCatalogEntry> projectionEntries = await _querySession.Query<CartridgeCatalogEntry>()
                    .ToListAsync(cancellationToken).ConfigureAwait(false);
                Dictionary<MlrbId, CartridgeCatalogEntry> overlays = projectionEntries
                                                                   .Where(entry => !entry.IsUserCreated)
                                                                   .ToDictionary(entry => entry.Id);
                List<CartridgeCatalogItem> items = [];
                HashSet<MlrbId> bundledIds = [];
                foreach (CartridgeReferenceEntry referenceEntry in referenceCatalog.Entries)
                {
                    bundledIds.Add(referenceEntry.Id);
                    overlays.TryGetValue(referenceEntry.Id, out CartridgeCatalogEntry? overlay);
                    CartridgeCatalogItem item = new(referenceEntry.Id,
                                                     referenceEntry.DisplayName,
                                                     null,
                                                     referenceEntry.Sources,
                                                     referenceEntry.Aliases.Concat(overlay?.UserAliases ?? []).Distinct().ToArray(),
                                                     referenceEntry.UseTags,
                                                     null,
                                                     0,
                                                     0,
                                                     true,
                                                     false,
                                                     true);
                    items.Add(item);
                }

                foreach (CartridgeCatalogEntry entry in projectionEntries)
                {
                    if (entry.IsUserCreated)
                    {
                        if (bundledIds.Contains(entry.Id))
                        {
                            return Result.Fail<CatalogData>(
                                $"Cartridge ID '{entry.Id}' is both a bundled identity and a user-created entry.");
                        }

                        items.Add(new CartridgeCatalogItem(entry.Id,
                                                            entry.Name ?? string.Empty,
                                                            entry.CommonName,
                                                            [],
                                                            entry.UserAliases,
                                                            entry.UseTags,
                                                            entry.ProjectileDiameter,
                                                            entry.LegacyProjectileDiameterMetric,
                                                            entry.LegacyProjectileDiameterImperial,
                                                            false,
                                                            true,
                                                            entry.IsActive));
                    }
                    else if (!bundledIds.Contains(entry.Id))
                    {
                        return Result.Fail<CatalogData>(
                            $"User alias overlay '{entry.Id}' has no matching embedded cartridge identity.");
                    }
                }

                return Result.Ok(new CatalogData(items));
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception exception)
            {
                _logger.Error(exception, "Failed to load the combined cartridge catalog.");
                return Result.Fail<CatalogData>(exception.Message);
            }
        }

        async Task<Result> AppendOrStartAliasStreamAsync(MlrbId cartridgeId,
                                                         CartridgeAliasAdded aliasAdded,
                                                         CancellationToken cancellationToken)
        {
            try
            {
                IReadOnlyList<IEvent> events = await _documentSession.Events.FetchStreamAsync(
                    cartridgeId.ToGuid(),
                    token: cancellationToken).ConfigureAwait(false);
                if (events.Count == 0)
                {
                    _documentSession.Events.StartStream<CartridgeCatalogEntry>(cartridgeId.ToGuid(), aliasAdded);
                }
                else
                {
                    _documentSession.Events.Append(cartridgeId.ToGuid(), aliasAdded);
                }

                await _documentSession.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                return Result.Ok();
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception exception)
            {
                _logger.Error(exception, "Failed to add a user alias to cartridge {CartridgeId}.", cartridgeId);
                return Result.Fail(exception.Message);
            }
        }

        async Task<Result> AppendToExistingStreamAsync(MlrbId cartridgeId, object cartridgeEvent,
                                                       CancellationToken cancellationToken)
        {
            try
            {
                IReadOnlyList<IEvent> events = await _documentSession.Events.FetchStreamAsync(
                    cartridgeId.ToGuid(),
                    token: cancellationToken).ConfigureAwait(false);
                if (events.Count == 0)
                {
                    return Result.Fail("The cartridge event stream does not exist.");
                }

                _documentSession.Events.Append(cartridgeId.ToGuid(), cartridgeEvent);
                await _documentSession.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                return Result.Ok();
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception exception)
            {
                _logger.Error(exception, "Failed to append an event to cartridge {CartridgeId}.", cartridgeId);
                return Result.Fail(exception.Message);
            }
        }

        static IReadOnlyList<CartridgeCatalogItem> FindMatches(string name, IEnumerable<CartridgeCatalogItem> items)
        {
            string normalizedName = NormalizeName(name);
            if (normalizedName.Length == 0)
            {
                return [];
            }

            return items.Where(item => item.SearchNames().Any(searchName => NormalizeName(searchName) == normalizedName))
                        .ToArray();
        }

        static Result<string> ValidateName(string? name) => string.IsNullOrWhiteSpace(name)
            ? Result.Fail<string>("A cartridge name is required.")
            : Result.Ok(name.Trim());

        static Result<CartridgeProjectileDiameter?> ValidateDiameter(decimal? value, CartridgeDiameterUnit? unit)
        {
            if (value is null && unit is null)
            {
                return Result.Ok<CartridgeProjectileDiameter?>(null);
            }

            if (value is null || unit is null)
            {
                return Result.Fail<CartridgeProjectileDiameter?>("A diameter value and unit must be provided together.");
            }

            if (value <= 0 || !Enum.IsDefined(unit.Value))
            {
                return Result.Fail<CartridgeProjectileDiameter?>("Projectile diameter must be positive and use a supported unit.");
            }

            return Result.Ok<CartridgeProjectileDiameter?>(new CartridgeProjectileDiameter { Value = value.Value, Unit = unit.Value });
        }

        static Result ValidateUseTags(IReadOnlyList<CartridgeUseType> useTags) =>
            useTags is null || useTags.Any(tag => !Enum.IsDefined(tag)) || useTags.Distinct().Count() != useTags.Count
                ? Result.Fail("Use tags must be unique valid cartridge types.")
                : Result.Ok();

        static string CleanOptionalName(string? name) => string.IsNullOrWhiteSpace(name) ? string.Empty : name.Trim();

        public static string NormalizeName(string? name) =>
            string.Join(' ', (name ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
                  .ToLowerInvariant();

        static string PossibleMatchesMessage(IEnumerable<CartridgeCatalogItem> matches) =>
            "Possible cartridge matches require manual review: " +
            string.Join("; ", matches.Select(item => $"{item.Name} [{item.Id}]")) +
            ". Add an alias to the selected ID, or confirm that a distinct identity is intended.";

        static string ErrorsToMessage(IEnumerable<IError> errors) => string.Join("; ", errors.Select(error => error.Message));

        sealed record CatalogData(IReadOnlyList<CartridgeCatalogItem> Items);
    }

    public static class CartridgeCatalogItemExtensions
    {
        public static IEnumerable<string> SearchNames(this CartridgeCatalogItem item)
        {
            yield return item.Name;
            if (!string.IsNullOrWhiteSpace(item.CommonName))
            {
                yield return item.CommonName;
            }

            foreach (CartridgeSourceDesignation source in item.Sources)
            {
                yield return source.Designation;
                if (!string.IsNullOrWhiteSpace(source.FullName))
                {
                    yield return source.FullName;
                }
            }

            foreach (CartridgeAlias alias in item.Aliases)
            {
                yield return alias.Name;
            }
        }
    }
}