using MyLittleRangeBook.Firearms;
using MyLittleRangeBook.RangeSessions;

namespace MyLittleRangeBook.Tests.RangeSessions
{
    public class RangeSessionEventWriterTests
    {
        [Fact]
        public void CollectFirearmSideEffects_WithRange_IncludesUsageAmmoAndNote()
        {
            Guid correlationId = Guid.CreateVersion7();
            Guid causationId = Guid.CreateVersion7();

            List<object> events = RangeSessionEventWriter.CollectFirearmSideEffects(
                "Rifle",
                "Local Range",
                20,
                "223 Rem",
                "Zero confirmed",
                correlationId,
                causationId,
                DateTimeOffset.UtcNow);

            events.Count.ShouldBe(3);
            events.OfType<FirearmUsedAtRange>().Count().ShouldBe(1);
            events.OfType<FirearmUsedAmmo>().Count().ShouldBe(1);
            events.OfType<FirearmNoteAdded>().Count().ShouldBe(1);
            events.OfType<FirearmRoundCountAltered>().ShouldBeEmpty();

            FirearmUsedAtRange usage = events.OfType<FirearmUsedAtRange>().Single();
            usage.CorrelationId.ShouldBe(correlationId);
            usage.CausationId.ShouldBe(causationId);
        }

        [Fact]
        public void CollectFirearmSideEffects_WithoutRange_IncludesRoundDelta()
        {
            List<object> events = RangeSessionEventWriter.CollectFirearmSideEffects(
                "Rifle",
                "",
                -5,
                null,
                null,
                Guid.CreateVersion7(),
                Guid.CreateVersion7(),
                DateTimeOffset.UtcNow);

            events.Count.ShouldBe(1);
            FirearmRoundCountAltered roundCount = events.OfType<FirearmRoundCountAltered>().Single();
            roundCount.RoundsDelta.ShouldBe(-5);
        }
    }
}
