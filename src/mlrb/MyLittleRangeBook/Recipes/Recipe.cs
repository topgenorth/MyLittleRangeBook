using System.Text.Json.Serialization;
using JasperFx;
using MyLittleRangeBook.Models;

namespace MyLittleRangeBook.Recipes
{
    /// <summary>
    ///     The components and measurements used to assemble ammunition for one cartridge, with every revision of them.
    /// </summary>
    public class Recipe : IRevisioned
    {
        [Identity]
        public MlrbId Id { get; set; } = MlrbId.Empty;

        /// <summary>
        ///     The version of the event stream. Unlike <see cref="RecipeRevision.Number" />, every event increases it.
        /// </summary>
        public int Version { get; set; }

        /// <summary>
        ///     The name, trimmed, with the casing it was entered with.
        /// </summary>
        public string Name { get; set; } = string.Empty;

        /// <summary>
        ///     The cartridge catalog entry that this recipe is for. It never changes.
        /// </summary>
        public MlrbId CartridgeId { get; set; } = MlrbId.Empty;

        /// <summary>
        ///     What makes a recipe's name unique within its cartridge. Archived recipes keep their name reserved.
        /// </summary>
        public string NameKey => CreateNameKey(CartridgeId, Name);

        /// <summary>
        ///     The recipe that this one is a variant of, or null if it isn't a variant.
        /// </summary>
        public RecipeParent? Parent { get; set; }

        public bool IsArchived { get; set; }

        /// <summary>
        ///     Every revision, oldest first.
        /// </summary>
        public List<RecipeRevision> Revisions { get; set; } = [];

        /// <summary>
        ///     The firearms that this recipe is linked to. A firearm's cartridge can change after it is linked; see
        ///     <see cref="FirearmLink.IsMismatched" />.
        /// </summary>
        public List<Guid> FirearmIds { get; set; } = [];

        /// <summary>
        ///     The predicted and actual velocities of every revision, in the order they were recorded.
        /// </summary>
        public List<RecipeVelocity> Velocities { get; set; } = [];

        /// <summary>
        ///     The highest velocity number so far, including velocities that were removed.
        /// </summary>
        public int LastVelocityNumber { get; set; }

        /// <summary>
        ///     The attached files of every revision and of the whole recipe, in the order they were added.
        /// </summary>
        public List<RecipeAttachment> Attachments { get; set; } = [];

        /// <summary>
        ///     The highest attachment number so far, including attachments that were removed.
        /// </summary>
        public int LastAttachmentNumber { get; set; }

        public List<Note> Notes { get; set; } = [];
        public DateTimeOffset Created { get; set; }
        public DateTimeOffset Modified { get; set; }
        public Guid CorrelationId { get; set; } = Guid.Empty;
        public Guid CausationId { get; set; } = Guid.Empty;

        [JsonIgnore]
        public RecipeRevision CurrentRevision => Revisions[^1];

        /// <summary>
        ///     The number that the next velocity will get.
        /// </summary>
        [JsonIgnore]
        public int NextVelocityNumber => LastVelocityNumber + 1;

        /// <summary>
        ///     The number that the next attachment will get.
        /// </summary>
        [JsonIgnore]
        public int NextAttachmentNumber => LastAttachmentNumber + 1;

        public static string CreateNameKey(MlrbId cartridgeId, string name) =>
            $"{cartridgeId}/{name.Trim().ToLowerInvariant()}";

        /// <summary>
        ///     Finds a revision by its number, or the current one if there is no number.
        /// </summary>
        public Result<RecipeRevision> FindRevision(int? number = null)
        {
            RecipeRevision? revision = number is null
                ? CurrentRevision
                : Revisions.FirstOrDefault(candidate => candidate.Number == number);
            return revision is null
                ? Result.Fail<RecipeRevision>(
                    $"Recipe '{Name}' has no revision {number}. Its current revision is {CurrentRevision.Number}.")
                : revision;
        }

        public Result<RecipeAttachment> FindAttachment(int number) =>
            Attachments.FirstOrDefault(attachment => attachment.Number == number) is { } found
                ? found
                : Result.Fail<RecipeAttachment>($"Recipe '{Name}' has no attachment {number}.");

        /// <summary>
        ///     The attachments of the whole recipe, and then those of one revision, or of every revision in order.
        /// </summary>
        /// <param name="revisionNumber">The revision, or null for every revision.</param>
        public IReadOnlyList<RecipeAttachment> FindAttachments(int? revisionNumber = null) =>
            Attachments.Where(attachment => revisionNumber is null || attachment.RevisionNumber is null ||
                                            attachment.RevisionNumber == revisionNumber)
                       .OrderBy(attachment => attachment.RevisionNumber ?? 0)
                       .ThenBy(attachment => attachment.Number)
                       .ToArray();

        public void Apply(RecipeCreated e)
        {
            Name        = e.Name;
            CartridgeId = e.CartridgeId;
            Created     = e.OccurredUtc;
            Revisions   = [new RecipeRevision(1, e.Values, null, e.OccurredUtc)];
            ApplyMetadata(e.CorrelationId, e.CausationId, e.OccurredUtc);
        }

        public void Apply(RecipeVariantCreated e)
        {
            Name        = e.Name;
            CartridgeId = e.CartridgeId;
            Parent      = new RecipeParent(e.ParentRecipeId, e.ParentRevisionNumber);
            Created     = e.OccurredUtc;
            Revisions   = [new RecipeRevision(1, e.Values, null, e.OccurredUtc)];
            ApplyMetadata(e.CorrelationId, e.CausationId, e.OccurredUtc);
        }

        public void Apply(RecipeRevised e)
        {
            Revisions.Add(new RecipeRevision(CurrentRevision.Number + 1,
                                             CurrentRevision.Values with { Details = e.Details },
                                             e.Reason,
                                             e.OccurredUtc));
            ApplyMetadata(e.CorrelationId, e.CausationId, e.OccurredUtc);
        }

        public void Apply(RecipeCorrected e)
        {
            Revisions[^1] = CurrentRevision with { Values = e.Values, CorrectedUtc = e.OccurredUtc };
            ApplyMetadata(e.CorrelationId, e.CausationId, e.OccurredUtc);
        }

        public void Apply(RecipeRenamed e)
        {
            Name = e.Name;
            ApplyMetadata(e.CorrelationId, e.CausationId, e.OccurredUtc);
        }

        public void Apply(RecipeNoteAdded e)
        {
            Notes.Add(new Note
            {
                Content     = e.Text,
                NoteType    = "recipe",
                CreatedUtc  = e.OccurredUtc,
                ModifiedUtc = e.OccurredUtc
            });
            ApplyMetadata(e.CorrelationId, e.CausationId, e.OccurredUtc);
        }

        public void Apply(RecipeLinkedToFirearm e)
        {
            FirearmIds.Add(e.FirearmId);
            ApplyMetadata(e.CorrelationId, e.CausationId, e.OccurredUtc);
        }

        public void Apply(RecipeUnlinkedFromFirearm e)
        {
            FirearmIds.Remove(e.FirearmId);
            ApplyMetadata(e.CorrelationId, e.CausationId, e.OccurredUtc);
        }

        public void Apply(RecipePredictedVelocityAdded e)
        {
            AddVelocity(new RecipeVelocity(NextVelocityNumber, e.RevisionNumber, e.OccurredUtc, e.Velocity, null));
            ApplyMetadata(e.CorrelationId, e.CausationId, e.OccurredUtc);
        }

        public void Apply(RecipeActualVelocityAdded e)
        {
            AddVelocity(new RecipeVelocity(NextVelocityNumber, e.RevisionNumber, e.OccurredUtc, null, e.Velocity));
            ApplyMetadata(e.CorrelationId, e.CausationId, e.OccurredUtc);
        }

        public void Apply(RecipeVelocityRemoved e)
        {
            Velocities.RemoveAll(velocity => velocity.Number == e.VelocityNumber);
            ApplyMetadata(e.CorrelationId, e.CausationId, e.OccurredUtc);
        }

        public void Apply(RecipeAttachmentAdded e)
        {
            Attachments.Add(new RecipeAttachment(e.AttachmentNumber, e.RevisionNumber, e.Kind, e.FileName, e.MediaType,
                                                 e.ByteLength, e.ContentHash, e.MediaAssetId, e.Note, e.OccurredUtc));
            LastAttachmentNumber = e.AttachmentNumber;
            ApplyMetadata(e.CorrelationId, e.CausationId, e.OccurredUtc);
        }

        public void Apply(RecipeAttachmentRemoved e)
        {
            Attachments.RemoveAll(attachment => attachment.Number == e.AttachmentNumber);
            ApplyMetadata(e.CorrelationId, e.CausationId, e.OccurredUtc);
        }

        public void Apply(RecipeArchived e)
        {
            IsArchived = true;
            ApplyMetadata(e.CorrelationId, e.CausationId, e.OccurredUtc);
        }

        public void Apply(RecipeRestored e)
        {
            IsArchived = false;
            ApplyMetadata(e.CorrelationId, e.CausationId, e.OccurredUtc);
        }

        void AddVelocity(RecipeVelocity velocity)
        {
            Velocities.Add(velocity);
            LastVelocityNumber = velocity.Number;
        }

        void ApplyMetadata(Guid correlationId, Guid causationId, DateTimeOffset occurredUtc)
        {
            CorrelationId = correlationId;
            CausationId   = causationId;
            Modified      = occurredUtc;
        }
    }

    /// <summary>
    ///     The recipe, and the revision of it, that a variant was created from.
    /// </summary>
    public sealed record RecipeParent(MlrbId RecipeId, int RevisionNumber);

    /// <summary>
    ///     A numbered state of a recipe.
    /// </summary>
    /// <param name="Number">Starts at 1, and only goes up.</param>
    /// <param name="Reason">Why the load was changed, if the user said.</param>
    /// <param name="CorrectedUtc">When the values were last corrected, if they were.</param>
    public sealed record RecipeRevision(
        int             Number,
        RecipeValues    Values,
        string?         Reason,
        DateTimeOffset  CreatedUtc,
        DateTimeOffset? CorrectedUtc = null);
}
