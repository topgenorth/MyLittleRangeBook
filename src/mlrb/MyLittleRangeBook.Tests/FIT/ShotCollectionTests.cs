using MyLittleRangeBook.FIT.Model;

namespace MyLittleRangeBook.Tests.FIT
{
    public class ShotCollectionTests
    {
        [Fact]
        public void MaxSpeedAndExtremeSpread_UseActiveShots()
        {
            ShotCollection shots = new();
            shots.Add(new Shot { ShotNumber = 1, Speed = new ShotSpeed(100, "fps") });
            shots.Add(new Shot { ShotNumber = 2, Speed = new ShotSpeed(200, "fps") });
            shots.Add(new Shot { ShotNumber = 3, Speed = new ShotSpeed(900, "fps"), IgnoreShot = true });

            shots.MaxSpeed.Value.ShouldBe(200);
            shots.ExtremeSpread.Value.ShouldBe(100);
        }

        [Fact]
        public void MaxSpeedAndExtremeSpread_AreZeroWhenThereAreNoActiveShots()
        {
            ShotCollection shots = new();
            shots.Add(new Shot { ShotNumber = 1, Speed = new ShotSpeed(100, "fps"), IgnoreShot = true });

            shots.MaxSpeed.Value.ShouldBe(0);
            shots.ExtremeSpread.Value.ShouldBe(0);
        }
    }
}
