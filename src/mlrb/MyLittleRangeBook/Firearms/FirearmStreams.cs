using Fisher;
using Fisher.Exceptions;
using JasperFx.Events;
using MyLittleRangeBook.Models;

namespace MyLittleRangeBook.Firearms
{
    /// <summary>
    ///     Finds or starts the event stream of a <see cref="Firearm" /> by its name. Names are matched ignoring case and
    ///     surrounding whitespace (see <see cref="Firearm.NormalizeName" />).
    /// </summary>
    /// <remarks>
    ///     Nothing here saves. The caller appends its own events and calls <c>SaveChangesAsync</c>, so a new firearm and
    ///     the events about it commit together. If another writer creates the same firearm first, that save is refused by
    ///     the natural key.
    /// </remarks>
    public static class FirearmStreams
    {
        /// <summary>
        ///     Get the stream id of the firearm with this name, or start a stream for a new firearm if there isn't one.
        /// </summary>
        /// <param name="session">The session that will save the new stream, if one is started.</param>
        /// <param name="firearmName">The firearm name as the user entered it.</param>
        /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
        /// <returns>The firearm's stream id, or a failure if the name is blank.</returns>
        public static async Task<Result<Guid>> FetchOrStartFirearmAsync(this IDocumentSession session,
                                                                        string?               firearmName,
                                                                        MlrbId                cartridgeId,
                                                                        FirearmType           type,
                                                                        CancellationToken     cancellationToken = default)
        {
            Result validation = FirearmDetailsValidator.Validate(firearmName, cartridgeId, type);
            if (validation.IsFailed)
            {
                return Result.Fail<Guid>(validation.Errors[0].Message);
            }

            string name = firearmName!.Trim();
            try
            {
                IEventStream<Firearm> stream =
                    await session.Events.FetchForWritingByNaturalKey<Firearm, string>(Firearm.NormalizeName(name),
                                                                                         cancellationToken)
                                 .ConfigureAwait(false);
                return stream.Id;
            }
            catch (UnknownNaturalKeyException)
            {
                Guid firearmId = Guid.CreateVersion7();
                Guid commandId = Guid.CreateVersion7();
                session.Events.StartStream<Firearm>(firearmId,
                                                    new FirearmCreated(name,
                                                                       DateTimeOffset.UtcNow,
                                                                       commandId,
                                                                       cartridgeId,
                                                                       type));
                return firearmId;
            }
        }

        public static async Task<Result<Guid>> FindFirearmAsync(this IDocumentSession session,
                                                                 string? firearmName,
                                                                 CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(firearmName))
            {
                return Result.Fail<Guid>("A firearm name is required.");
            }

            try
            {
                IEventStream<Firearm> stream = await session.Events.FetchForWritingByNaturalKey<Firearm, string>(
                    Firearm.NormalizeName(firearmName.Trim()), cancellationToken).ConfigureAwait(false);
                return stream.Id;
            }
            catch (UnknownNaturalKeyException)
            {
                return Result.Fail<Guid>($"Firearm '{firearmName.Trim()}' was not found. Add the firearm with its cartridge and type before importing files.");
            }
        }
    }
}
