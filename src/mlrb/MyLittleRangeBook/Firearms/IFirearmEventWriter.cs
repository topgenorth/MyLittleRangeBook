using MyLittleRangeBook.Models;

namespace MyLittleRangeBook.Firearms
{
    public interface IFirearmEventWriter
    {
        Task<Result<Guid>> CreateAsync(string? firearmName,
                                       MlrbId cartridgeId,
                                       FirearmType type,
                                       CancellationToken cancellationToken = default);

        Task<Result<DateTimeOffset>> UpdateDetailsAsync(Guid firearmId,
                                                        MlrbId cartridgeId,
                                                        FirearmType type,
                                                        string? modificationDescription = null,
                                                        CancellationToken cancellationToken = default);

        /// <summary>
        ///     Record that a firearm is being used again. Succeeds without recording anything if it is already active.
        /// </summary>
        /// <param name="firearmName">The name, ignoring case and surrounding whitespace.</param>
        /// <param name="note">Why the status changed; added to the firearm's notes.</param>
        /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
        Task<Result<FirearmStatusChange>> ActivateAsync(string? firearmName,
                                                        string? note = null,
                                                        CancellationToken cancellationToken = default);

        /// <summary>
        ///     Record that a firearm is no longer being used. Succeeds without recording anything if it is already
        ///     inactive.
        /// </summary>
        /// <param name="firearmName">The name, ignoring case and surrounding whitespace.</param>
        /// <param name="note">Why the status changed; added to the firearm's notes.</param>
        /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
        Task<Result<FirearmStatusChange>> DeactivateAsync(string? firearmName,
                                                          string? note = null,
                                                          CancellationToken cancellationToken = default);

        Task<Result<FirearmImageAddedToFirearm>> AddImageAsync(Guid firearmId,
                                                               string originalFileName,
                                                               string mediaType,
                                                               byte[] imageBytes,
                                                               CancellationToken cancellationToken = default);
    }
}