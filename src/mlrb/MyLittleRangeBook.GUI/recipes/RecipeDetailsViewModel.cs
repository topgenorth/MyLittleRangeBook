using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using MyLittleRangeBook.Models;
using MyLittleRangeBook.Recipes;

namespace MyLittleRangeBook.GUI
{
    /// <summary>
    ///     Everything recorded about one recipe, with one of its revisions selected.
    /// </summary>
    public partial class RecipeDetailsViewModel : ViewModelBase
    {
        /// <param name="revisionNumber">The revision to select, or null for the current one.</param>
        public RecipeDetailsViewModel(RecipeWithCartridge            item,
                                      RelatedRecipes                 related,
                                      IReadOnlyList<FirearmLink>     firearmLinks,
                                      IReadOnlyList<VelocityDetails> velocities,
                                      int?                           revisionNumber = null)
        {
            Item          = item;
            CartridgeName = item.CartridgeName;
            Parent        = RecipeText.DescribeParent(Recipe, related);
            Variants      = related.Variants.Select(RecipeText.DescribeVariant).ToArray();
            Firearms      = firearmLinks.Select(link => new RecipeFirearmViewModel(link)).ToArray();
            Notes         = Recipe.Notes.Select(note => new RecipeNoteViewModel(note)).ToArray();

            ILookup<int, VelocityText> velocitiesByRevision =
                velocities.Select(RecipeText.Describe).ToLookup(velocity => velocity.RevisionNumber);
            List<RecipeRevisionViewModel> revisions = [];
            RecipeRevision?               previous  = null;
            foreach (RecipeRevision revision in Recipe.Revisions)
            {
                revisions.Add(new RecipeRevisionViewModel(revision, previous, revision == Recipe.CurrentRevision,
                                                          velocitiesByRevision[revision.Number].ToArray()));
                previous = revision;
            }

            revisions.Reverse();
            Revisions        = revisions;
            SelectedRevision = revisions.FirstOrDefault(revision => revision.Number == revisionNumber) ?? revisions[0];
        }

        public RecipeWithCartridge Item { get; }
        public Recipe Recipe => Item.Recipe;
        public string Name => Recipe.Name;
        public string Id => Recipe.Id.ToString();
        public bool IsArchived => Recipe.IsArchived;
        public bool CanChange => !IsArchived;
        public string CartridgeName { get; }

        /// <summary>
        ///     The recipe that this one was created from, or null if it isn't a variant.
        /// </summary>
        public string? Parent { get; }

        public IReadOnlyList<string> Variants { get; }
        public IReadOnlyList<RecipeFirearmViewModel> Firearms { get; }
        public IReadOnlyList<RecipeNoteViewModel> Notes { get; }

        /// <summary>
        ///     Newest first.
        /// </summary>
        public IReadOnlyList<RecipeRevisionViewModel> Revisions { get; }

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(CanChangeValues))]
        public partial RecipeRevisionViewModel? SelectedRevision { get; set; }

        /// <summary>
        ///     Whether the selected revision can be revised or corrected. Older revisions can't.
        /// </summary>
        public bool CanChangeValues => !IsArchived && SelectedRevision is { IsCurrent: true };
    }

    public sealed class RecipeFirearmViewModel(FirearmLink link)
    {
        public Guid Id => link.Firearm.Id;
        public string Name => link.Firearm.Name;
        public string Text { get; } = RecipeText.Describe(link);
    }

    public sealed class RecipeNoteViewModel(Note note)
    {
        public string Date { get; } = RecipeText.Date(note.CreatedUtc);
        public string Content => note.Content;
    }

    public sealed class RecipeRevisionViewModel(
        RecipeRevision              revision,
        RecipeRevision?             previous,
        bool                        isCurrent,
        IReadOnlyList<VelocityText> velocities)
    {
        public int Number => revision.Number;
        public bool IsCurrent => isCurrent;
        public string Title { get; } = $"Revision {revision.Number}{(isCurrent ? " (current)" : "")}: " +
                                       RecipeText.When(revision);
        public string? Reason => revision.Reason;

        /// <summary>
        ///     The recorded values, and the ones that this revision removed.
        /// </summary>
        public IReadOnlyList<RecipeValueViewModel> Values { get; } = CompareValues(previous?.Values, revision.Values);

        public IReadOnlyList<VelocityText> Velocities => velocities;

        static RecipeValueViewModel[] CompareValues(RecipeValues? previous, RecipeValues current)
        {
            IReadOnlyList<RecipeValueText> currentValues = RecipeText.Describe(current);
            return RecipeText.Describe(previous ?? current)
                             .Zip(currentValues)
                             .Where(pair => pair.First.Value.Length > 0 || pair.Second.Value.Length > 0)
                             .Select(pair => new RecipeValueViewModel(
                                         pair.Second.Label,
                                         RecipeText.OrNone(pair.Second.Value),
                                         pair.First.Value == pair.Second.Value
                                             ? null
                                             : $"was {RecipeText.OrNone(pair.First.Value)}"))
                             .ToArray();
        }
    }

    /// <param name="Change">What the value was in the revision before, or null if it is the same.</param>
    public sealed record RecipeValueViewModel(string Label, string Value, string? Change)
    {
        public bool IsChanged => Change is not null;
    }
}
