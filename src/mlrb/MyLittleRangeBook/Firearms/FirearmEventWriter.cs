using System.Security.Cryptography;
using Fisher;
using Fisher.Linq;

namespace MyLittleRangeBook.Firearms
{
    public sealed class FirearmEventWriter : IFirearmEventWriter
    {
        const string InsertImageSql = "INSERT INTO media_assets (image_id, image_data) VALUES (?, ?);";
        readonly ILogger          _logger;
        readonly IDocumentSession _session;

        public FirearmEventWriter(IDocumentSession session, ILogger logger)
        {
            _session = session;
            _logger = logger;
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
                if (firearm is null || !firearm.IsActive)
                {
                    return Result.Fail<FirearmImageAddedToFirearm>($"Active firearm {firearmId} was not found.");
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
    }
}