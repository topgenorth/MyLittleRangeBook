using System.Security.Cryptography;
using Fisher;
using Fisher.Linq;
using MyLittleRangeBook.Cartridges;
using MyLittleRangeBook.Models;

namespace MyLittleRangeBook.Firearms
{
    public sealed class FirearmEventWriter : IFirearmEventWriter
    {
        const string InsertImageSql = "INSERT INTO media_assets (image_id, image_data) VALUES (?, ?);";
        readonly ILogger          _logger;
        readonly IDocumentSession _session;
        readonly ICartridgeCatalogService _cartridgeCatalogService;

        public FirearmEventWriter(IDocumentSession session,
                                  ICartridgeCatalogService cartridgeCatalogService,
                                  ILogger logger)
        {
            _session                 = session;
            _cartridgeCatalogService = cartridgeCatalogService;
            _logger                  = logger;
        }

        public async Task<Result<Guid>> CreateAsync(string? firearmName,
                                                    MlrbId cartridgeId,
                                                    FirearmType type,
                                                    CancellationToken cancellationToken = default)
        {
            Result detailsValidation = FirearmDetailsValidator.Validate(firearmName, cartridgeId, type);
            if (detailsValidation.IsFailed)
            {
                return Result.Fail<Guid>(ErrorsToMessage(detailsValidation));
            }

            try
            {
                Result validation = await ValidateCartridgeIsActiveAsync(cartridgeId, cancellationToken)
                    .ConfigureAwait(false);
                if (validation.IsFailed)
                {
                    return Result.Fail<Guid>(ErrorsToMessage(validation));
                }

                string name = firearmName!.Trim();
                string nameKey = Firearm.NormalizeName(name);
                IReadOnlyList<Firearm> existingFirearms = await _session.Query<Firearm>()
                    .Where(firearm => firearm.NameKey == nameKey)
                    .ToListAsync(cancellationToken)
                    .ConfigureAwait(false);
                if (existingFirearms.Count > 0)
                {
                    return Result.Fail<Guid>(existingFirearms[0].IsActive
                        ? $"A firearm named '{name}' already exists."
                        : $"A firearm named '{name}' already exists, but it is inactive. Reactivate it, or choose another name.");
                }

                Result<Guid> firearmResult = await _session.FetchOrStartFirearmAsync(
                    name,
                    cartridgeId,
                    type,
                    cancellationToken).ConfigureAwait(false);
                if (firearmResult.IsFailed)
                {
                    return Result.Fail<Guid>(ErrorsToMessage(firearmResult));
                }

                await _session.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                return firearmResult;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception exception)
            {
                _logger.Error(exception, "Failed to create firearm {FirearmName}.", firearmName);
                return Result.Fail<Guid>(exception.ToError());
            }
        }

        public async Task<Result<DateTimeOffset>> UpdateDetailsAsync(Guid firearmId,
                                                                     MlrbId cartridgeId,
                                                                     FirearmType type,
                                                                     string? modificationDescription = null,
                                                                     CancellationToken cancellationToken = default)
        {
            if (firearmId == Guid.Empty)
            {
                return Result.Fail<DateTimeOffset>("A firearm ID is required.");
            }

            Result detailsValidation = FirearmDetailsValidator.ValidateDetails(cartridgeId, type);
            if (detailsValidation.IsFailed)
            {
                return Result.Fail<DateTimeOffset>(ErrorsToMessage(detailsValidation));
            }

            try
            {
                IReadOnlyList<Firearm> firearms = await _session.Query<Firearm>()
                    .Where(firearm => firearm.Id == firearmId)
                    .ToListAsync(cancellationToken)
                    .ConfigureAwait(false);
                Firearm? firearm = firearms.SingleOrDefault();
                if (firearm is null)
                {
                    return Result.Fail<DateTimeOffset>($"Firearm {firearmId} was not found.");
                }

                bool detailsChanged = firearm.CartridgeId != cartridgeId || firearm.Type != type;
                if (detailsChanged)
                {
                    Result validation = await ValidateCartridgeIsActiveAsync(cartridgeId, cancellationToken)
                        .ConfigureAwait(false);
                    if (validation.IsFailed)
                    {
                        return Result.Fail<DateTimeOffset>(ErrorsToMessage(validation));
                    }
                }

                string description = modificationDescription?.Trim() ?? string.Empty;
                if (!detailsChanged && description.Length == 0)
                {
                    return Result.Ok(firearm.Modified);
                }

                Guid commandId = Guid.CreateVersion7();
                DateTimeOffset occurredUtc = DateTimeOffset.UtcNow;
                if (detailsChanged)
                {
                    _session.Events.Append(firearmId,
                        new FirearmDetailsChanged(firearm.Name,
                                                  cartridgeId,
                                                  type,
                                                  commandId,
                                                  commandId,
                                                  occurredUtc));
                }

                if (description.Length > 0)
                {
                    _session.Events.Append(firearmId,
                        new FirearmModified(firearm.Name,
                                            description,
                                            occurredUtc,
                                            commandId,
                                            commandId));
                }

                await _session.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                return Result.Ok(occurredUtc);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception exception)
            {
                _logger.Error(exception, "Failed to update firearm {FirearmId} details.", firearmId);
                return Result.Fail<DateTimeOffset>(exception.ToError());
            }
        }

        public Task<Result<FirearmStatusChange>> ActivateAsync(string? firearmName,
                                                               string? note = null,
                                                               CancellationToken cancellationToken = default) =>
            ChangeStatusAsync(firearmName, FirearmStatus.Active, note, cancellationToken);

        public Task<Result<FirearmStatusChange>> DeactivateAsync(string? firearmName,
                                                                 string? note = null,
                                                                 CancellationToken cancellationToken = default) =>
            ChangeStatusAsync(firearmName, FirearmStatus.Inactive, note, cancellationToken);

        async Task<Result<FirearmStatusChange>> ChangeStatusAsync(string? firearmName,
                                                                  FirearmStatus status,
                                                                  string? note,
                                                                  CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(firearmName))
            {
                return Result.Fail<FirearmStatusChange>("A firearm name is required.");
            }

            try
            {
                string nameKey = Firearm.NormalizeName(firearmName);
                IReadOnlyList<Firearm> firearms = await _session.Query<Firearm>()
                    .Where(firearm => firearm.NameKey == nameKey)
                    .ToListAsync(cancellationToken)
                    .ConfigureAwait(false);
                Firearm? firearm = firearms.SingleOrDefault();
                if (firearm is null)
                {
                    return Result.Fail<FirearmStatusChange>($"Firearm '{firearmName.Trim()}' was not found.");
                }

                if (firearm.Status == status)
                {
                    return Result.Ok(new FirearmStatusChange(firearm.Name, false, firearm.Modified));
                }

                string? trimmedNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
                DateTimeOffset occurredUtc = DateTimeOffset.UtcNow;
                object statusEvent = status == FirearmStatus.Active
                    ? new FirearmActivated(firearm.Name, occurredUtc, trimmedNote)
                    : new FirearmDeactivated(firearm.Name, occurredUtc, trimmedNote);
                _session.Events.Append(firearm.Id, statusEvent);
                await _session.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                return Result.Ok(new FirearmStatusChange(firearm.Name, true, occurredUtc));
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception exception)
            {
                _logger.Error(exception, "Failed to change the status of firearm {FirearmName} to {Status}.",
                              firearmName, status);
                return Result.Fail<FirearmStatusChange>(exception.ToError());
            }
        }

        public async Task<Result<FirearmImageAddedToFirearm>> AddImageAsync(Guid firearmId,
                                                                            string originalFileName,
                                                                            string mediaType,
                                                                            byte[] imageBytes,
                                                                            CancellationToken cancellationToken = default)
        {
            if (firearmId == Guid.Empty)
            {
                return Result.Fail<FirearmImageAddedToFirearm>("A firearm ID is required.");
            }

            if (string.IsNullOrWhiteSpace(originalFileName))
            {
                return Result.Fail<FirearmImageAddedToFirearm>("An original file name is required.");
            }

            if (string.IsNullOrWhiteSpace(mediaType))
            {
                return Result.Fail<FirearmImageAddedToFirearm>("An image media type is required.");
            }

            if (imageBytes is not { Length: > 0 })
            {
                return Result.Fail<FirearmImageAddedToFirearm>("The image file is empty.");
            }

            try
            {
                IReadOnlyList<Firearm> firearms = await _session.Query<Firearm>()
                    .Where(firearm => firearm.Id == firearmId)
                    .ToListAsync(cancellationToken)
                    .ConfigureAwait(false);
                Firearm? firearm = firearms.SingleOrDefault();
                if (firearm is null)
                {
                    return Result.Fail<FirearmImageAddedToFirearm>($"Firearm {firearmId} was not found.");
                }

                Guid commandId = Guid.CreateVersion7();
                FirearmImageAddedToFirearm imageEvent = new(firearm.Name,
                                                            Guid.CreateVersion7(),
                                                            commandId,
                                                            commandId,
                                                            Path.GetFileName(originalFileName.Replace('\\', '/')),
                                                            mediaType,
                                                            imageBytes.LongLength,
                                                            Convert.ToHexString(SHA256.HashData(imageBytes)),
                                                            DateTimeOffset.UtcNow);

                _session.QueueSqlCommand(InsertImageSql, imageEvent.ImageId.ToString("D"), imageBytes);
                _session.Events.Append(firearmId, imageEvent);
                await _session.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                return Result.Ok(imageEvent);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception exception)
            {
                _logger.Error(exception, "Failed to add an image to firearm {FirearmId}.", firearmId);
                return Result.Fail<FirearmImageAddedToFirearm>(exception.ToError());
            }
        }

        async Task<Result> ValidateCartridgeIsActiveAsync(MlrbId cartridgeId, CancellationToken cancellationToken)
        {
            Result<IReadOnlyList<CartridgeCatalogItem>> catalogResult = await _cartridgeCatalogService.GetAllAsync(
                cancellationToken: cancellationToken).ConfigureAwait(false);
            if (catalogResult.IsFailed)
            {
                return Result.Fail(ErrorsToMessage(catalogResult));
            }

            if (catalogResult.Value.All(cartridge => cartridge.Id != cartridgeId || !cartridge.IsActive))
            {
                return Result.Fail($"Active cartridge {cartridgeId} was not found.");
            }

            return Result.Ok();
        }

        static string ErrorsToMessage(ResultBase result) =>
            string.Join(Environment.NewLine, result.Errors.Select(error => error.Message));
    }
}