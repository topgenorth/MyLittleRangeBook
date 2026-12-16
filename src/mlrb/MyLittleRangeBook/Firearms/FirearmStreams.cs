using Fisher;
using Fisher.Exceptions;
using JasperFx.Events;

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
                                                                        CancellationToken     cancellationToken = default)
            => await session.FetchOrStartFirearmAsync(firearmName, Guid.Empty, cancellationToken).ConfigureAwait(false);

        /// <summary>
        ///     Get the stream id of the firearm with this name, or start a stream for a new firearm if there isn't one.
        /// </summary>
        /// <param name="session">The session that will save the new stream, if one is started.</param>
        /// <param name="firearmName">The firearm name as the user entered it.</param>
        /// <param name="causationId">The ID of the event that caused this firearm to be created.</param>
        /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
        /// <returns>The firearm's stream id, or a failure if the name is blank.</returns>
        public static async Task<Result<Guid>> FetchOrStartFirearmAsync(this IDocumentSession session,
                                                                        string?               firearmName,
                                                                        Guid                  causationId,
                                                                        CancellationToken     cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(firearmName))
            {
                return Result.Fail("A firearm name is required.");
            }

            string name = firearmName.Trim();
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
                session.Events.StartStream<Firearm>(firearmId,
                                                    new FirearmCreated(name, DateTimeOffset.UtcNow, causationId));
                return firearmId;
            }
        }
    }
}
