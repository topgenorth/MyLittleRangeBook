using MyLittleRangeBook.Firearms;
using MyLittleRangeBook.GUI;

namespace MyLittleRangeBook.GUI.Tests
{
    public class SimpleRangeSessionMergerTests
    {
        [Fact]
        public void NewSimpleRangeSessionDoc_MapsRoundCountAdjustmentDateAndAmmo()
        {
            SimpleRangeSessionViewModel viewModel = new()
            {
                EventDate = new DateTime(2026, 12, 14, 15, 30, 0),
                FirearmName = "Rifle",
                RangeName = string.Empty,
                RoundsFired = -12,
                AmmoDescription = "Ammo description",
                Notes = "Adjustment notes"
            };

            (_, List<object> events) = new SimpleRangeSessionMerger().NewSimpleRangeSessionDoc(viewModel);

            FirearmRoundCountAltered adjustment = Assert.Single(events.OfType<FirearmRoundCountAltered>());
            Assert.Equal(new DateOnly(2026, 12, 14), adjustment.EventDate);
            Assert.Equal("Ammo description", adjustment.AmmoDescription);

            FirearmNoteAdded note = Assert.Single(events.OfType<FirearmNoteAdded>());
            Assert.Equal("Adjustment notes", note.Text);
        }
    }
}