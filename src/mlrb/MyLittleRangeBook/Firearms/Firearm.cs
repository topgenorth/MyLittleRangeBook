using System.Text;
using JasperFx.Events.Aggregation;
using MyLittleRangeBook.Models;

namespace MyLittleRangeBook.Firearms
{

    public class Firearm
    {
        /// <summary>
        ///     Represents the unique identifier for a firearm entity.
        /// </summary>
        public Guid Id { get; set; } = Guid.Empty;

        public Guid CorrelationId { get; set; } = Guid.Empty;
        public Guid CausationId   { get; set; } = Guid.Empty;

        /// <summary>
        ///     The name of the firearm, trimmed, with the casing it was created with.  It must be unique to all the
        ///     firearms that belong to you (including firearms that are "inactive"), ignoring case and surrounding
        ///     whitespace.  See <see cref="NameKey" />.
        /// </summary>
        public string Name { get; set; } = string.Empty;

        public MlrbId CartridgeId { get; set; } = MlrbId.Empty;

        public FirearmType Type { get; set; } = FirearmType.Unknown;

        /// <summary>
        ///     The natural key of the firearm: <see cref="Name" /> normalized by <see cref="NormalizeName" />.  This is
        ///     what makes "Glock 19", "glock 19" and " GLOCK 19 " the same firearm.
        /// </summary>
        /// <remarks>
        ///     Always derived, never read back from a snapshot, because snapshots written before this property existed don't contain it.
        ///     Otherwise, updating such a snapshot would save an empty key, and the second one would violate the unique
        ///     index.
        /// </remarks>
        [NaturalKey]
        public string NameKey => NormalizeName(Name);

        /// <summary>
        ///     Gets or sets the date and time when the firearm was created.
        /// </summary>
        public DateTimeOffset Created { get; set; } = DateTimeOffset.UtcNow;

        /// <summary>
        ///     Represents the timestamp of the most recent modification made to the firearm entity.
        /// </summary>
        public DateTimeOffset Modified { get; set; } = DateTimeOffset.UtcNow;

        /// <summary>
        ///     Whether the firearm is in use. It doesn't affect the round count, or whether the firearm can be changed.
        /// </summary>
        public FirearmStatus Status { get; set; } = FirearmStatus.Active;

        /// <summary>
        ///     Query on this and not on <see cref="Status" />: snapshots written before <see cref="Status" /> existed
        ///     only contain this property.
        /// </summary>
        public bool IsActive => Status == FirearmStatus.Active;

        /// <summary>
        ///     Holds a list of Garmin Shotview CSC files for this firearm.
        /// </summary>
        public List<string> ShotViewCsvFiles { get; set; } = new();

        /// <summary>
        ///     Gets or sets the list of notes associated with the firearm.
        /// </summary>
        public List<Note> Notes { get; set; } = new();

        public List<FirearmImage> Images { get; set; } = new();


        public void Apply(FirearmActivated e) => ChangeStatus(FirearmStatus.Active, e.Note, e.OccurredUtc);

        public void Apply(FirearmBarrelChanged e)
        {
            StringBuilder sbBarrelChange = new StringBuilder("Barrel changed from ")
                                          .Append(e.OldBarrel)
                                          .Append(" to ")
                                          .Append(e.NewBarrel)
                                          .Append('.');
            AppendTextAsNote(sbBarrelChange.ToString());
        }

        public void Apply(FirearmCleaned e) =>
            AppendTextAsNote("Fiearm was cleaned.");

        public void Apply(FirearmCreated e)
        {
            Name        = e.FirearmName.Trim();
            CartridgeId = e.CartridgeId;
            Type        = e.Type;
            Created     = e.OccurredUtc;
            Modified    = e.OccurredUtc;
            CorrelationId = e.CausationId;
            CausationId = e.CausationId;
        }

        public void Apply(FirearmDetailsChanged e)
        {
            CartridgeId = e.CartridgeId;
            Type        = e.Type;
            Modified      = e.OccurredUtc;
            CorrelationId = e.CorrelationId;
            CausationId   = e.CausationId;
        }

        /// <summary>
        ///     Derives the natural key from the event alone, which is what Fisher needs to maintain the natural key
        ///     lookup at append time.
        /// </summary>
        [NaturalKeySource]
        public static string NaturalKeyFor(FirearmCreated e) => NormalizeName(e.FirearmName);

        /// <summary>
        ///     Normalizes a firearm name for comparison: surrounding whitespace is removed and case is ignored.
        /// </summary>
        /// <param name="firearmName">The name as the user entered it.</param>
        /// <returns>The normalized name, used as the natural key.</returns>
        public static string NormalizeName(string firearmName) => firearmName.Trim().ToLowerInvariant();

        public void Apply(FirearmDeactivated e) => ChangeStatus(FirearmStatus.Inactive, e.Note, e.OccurredUtc);

        public void Apply(FirearmModified e)
        {
            StringBuilder sbModified = new StringBuilder("Firearm modified:  ")
                                      .AppendLine()
                                      .Append(e.Description);
            AppendTextAsNote(sbModified.ToString(), e.OccurredUtc);
            Modified      = e.OccurredUtc;
            CorrelationId = e.CorrelationId;
            CausationId   = e.CausationId;
        }

        public void Apply(FirearmImageAddedToFirearm e)
        {
            if (Images.All(image => image.ImageId != e.ImageId))
            {
                Images.Add(new FirearmImage(e.ImageId,
                                            e.OriginalFileName,
                                            e.MediaType,
                                            e.ByteLength,
                                            e.ContentHash));
            }

            Modified      = e.OccurredUtc;
            CorrelationId = e.CorrelationId;
            CausationId   = e.CausationId;
        }

        public void Apply(FirearmNoteAdded e) => AppendTextAsNote(e.Text);

        public void Apply(FirearmSightingSystemChanged e)
        {
            StringBuilder sbSightsChanged = new StringBuilder("Changed sights from ")
                                           .Append(e.OldAimingSystem)
                                           .Append(" to ")
                                           .Append(e.NewAimingSystem)
                                           .Append(". ");
            AppendTextAsNote(sbSightsChanged.ToString());
        }

        public void Apply(GarminShotViewFileAddedToFirearm e) => ShotViewCsvFiles.Add(e.FileContents);

        void ChangeStatus(FirearmStatus status, string? note, DateTimeOffset occurredUtc)
        {
            Status   = status;
            Modified = occurredUtc;
            AppendTextAsNote(note, occurredUtc);
        }

        /// <summary>
        ///     Internal helper method to append the text the Notes property of the aggregate.
        /// </summary>
        /// <param name="text"></param>
        void AppendTextAsNote(string? text, DateTimeOffset? occurredUtc = null)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return;
            }

            DateTimeOffset timestamp = occurredUtc ?? DateTimeOffset.UtcNow;
            Note note = new()
            {
                Content = text.Trim(),
                NoteType = "firearm",
                CreatedUtc = timestamp,
                ModifiedUtc = timestamp
            };
            Notes.Add(note);
        }

        string CombineAllNotes()
        {
            StringBuilder sb = new();
            foreach (Note n in Notes.OrderBy(x => x.ModifiedUtc))
            {
                sb.AppendLine($"-- {n.ModifiedUtc:O}");
                sb.AppendLine(n.Content);
                sb.AppendLine(string.Empty);
            }

            return sb.ToString();
        }
    }
}