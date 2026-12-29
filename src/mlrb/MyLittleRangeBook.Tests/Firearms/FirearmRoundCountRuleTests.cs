using MyLittleRangeBook.Firearms;

namespace MyLittleRangeBook.Tests.Firearms
{
    public sealed class FirearmRoundCountRuleTests
    {
        static readonly DateOnly       EventDate = new(2026, 12, 15);
        static readonly Guid           Id        = Guid.CreateVersion7();
        static readonly DateTimeOffset Now       = DateTimeOffset.UtcNow;

        [Fact]
        public void CreatingASession_AddsItsRoundsAndStartsACount()
        {
            Changes(new SimpleRangeSessionCreatedFromGui(Id, Id, Id, EventDate, " Rifle ", "", 12, null, null, Now))
               .ShouldBe([new("Rifle", 12, StartsCount: true)]);
            Changes(new SimpleRangeSessionCreatedFromCli(Id, Id, Id, EventDate, " Rifle ", "", 12, null, null, Now))
               .ShouldBe([new("Rifle", 12, StartsCount: true)]);
        }

        [Fact]
        public void AlteringTheRoundCount_AddsTheDifferenceAndStartsACount() =>
            Changes(new FirearmRoundCountAltered("Rifle", Id, Id, -7, Now, EventDate))
               .ShouldBe([new("Rifle", -7, StartsCount: true)]);

        [Fact]
        public void ModifyingASession_AdjustsTheFirearmByTheDifference() =>
            Changes(Modified("Rifle", 10, " RIFLE ", 4)).ShouldBe([new("RIFLE", -6, StartsCount: false)]);

        [Fact]
        public void MovingASessionToAnotherFirearm_ChangesBoth() =>
            Changes(Modified("Rifle", 10, "Pistol", 4))
               .ShouldBe([new("Rifle", -10, StartsCount: false), new("Pistol", 4, StartsCount: true)]);

        [Fact]
        public void DeletingASession_TakesItsRoundsAway() =>
            Changes(new SimpleRangeSessionDeletedFromGui(Id, Id, Id, EventDate.ToDateTime(TimeOnly.MinValue), "Rifle",
                                                         "", 10, null, null, Now, Now))
               .ShouldBe([new("Rifle", -10, StartsCount: false)]);

        [Fact]
        public void ABlankFirearmName_ChangesNothing()
        {
            Changes(Modified("Rifle", 10, " ", 4)).ShouldBe([new("Rifle", -10, StartsCount: false)]);
            Changes(new FirearmRoundCountAltered(" ", Id, Id, 5, Now, EventDate)).ShouldBeEmpty();
        }

        [Fact]
        public void OtherEvents_ChangeNothing() => Changes(new FirearmDeactivated("Rifle", Now)).ShouldBeEmpty();

        static FirearmRoundCountChange[] Changes(object @event) => FirearmRoundCountRule.GetChanges(@event).ToArray();

        static SimpleRangeSessionModifiedFromGui Modified(string previousFirearmName, int previousRounds,
                                                          string firearmName,         int rounds) =>
            new(Id, Id, Id, EventDate, previousFirearmName, "", previousRounds, firearmName, "", rounds, null, null,
                Now);
    }
}
