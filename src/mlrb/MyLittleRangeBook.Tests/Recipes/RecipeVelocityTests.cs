using FluentResults;
using MyLittleRangeBook.Models;
using MyLittleRangeBook.Recipes;

namespace MyLittleRangeBook.Tests.Recipes
{
    public sealed class RecipeVelocityTests : IAsyncDisposable
    {
        static readonly DateOnly          s_date      = new(2026, 6, 1);
        static readonly PredictedVelocity s_predicted = new(Fps(2750m), "QuickLOAD", new(24m, LengthUnit.Inch));

        readonly RecipeTestDatabase _database = new();

        static CancellationToken CancellationToken => TestContext.Current.CancellationToken;
        static DateOnly Today => DateOnly.FromDateTime(DateTime.Now);

        public ValueTask DisposeAsync() => _database.DisposeAsync();

        [Fact]
        public async Task A_predicted_velocity_is_stored_as_entered_on_the_current_revision()
        {
            MlrbId id = (await CreateRevisedAsync()).Id;
            PredictedVelocity metric = new(new(838.2m, VelocityUnit.MetersPerSecond), " GRT ", new(610m, LengthUnit.Millimeter))
            {
                Note = "  "
            };

            (await AddAsync(id, metric)).Value.ShouldBe(new RecipeChange(true, 2));

            RecipeVelocity velocity = (await _database.LoadAsync(id)).Velocities.ShouldHaveSingleItem();
            velocity.Number.ShouldBe(1);
            velocity.RevisionNumber.ShouldBe(2);
            velocity.Actual.ShouldBeNull();
            velocity.Predicted.ShouldBe(metric with { Source = "GRT", Note = null });
        }

        [Fact]
        public async Task An_actual_velocity_keeps_everything_that_was_entered()
        {
            Recipe recipe  = await CreateRevisedAsync();
            Guid   firearm = await _database.CreateFirearmAsync();
            Guid   session = await _database.CreateRangeSessionAsync(s_date);
            ActualVelocity actual = new(Fps(2712.4m), firearm)
            {
                ShotDate          = s_date,
                ShotCount         = 5,
                StandardDeviation = 9.8m,
                ExtremeSpread     = 24m,
                BarrelLength      = new(24m, LengthUnit.Inch),
                Altitude          = new(-20m, AltitudeUnit.Meter),
                Temperature       = new(-5m, TemperatureUnit.Celsius),
                Humidity          = 0m,
                RangeSessionId    = session,
                Note              = "Cold barrel"
            };

            (await AddAsync(recipe.Id, actual, 1)).IsSuccess.ShouldBeTrue();

            RecipeVelocity velocity = (await _database.LoadAsync(recipe.Id)).Velocities.ShouldHaveSingleItem();
            velocity.RevisionNumber.ShouldBe(1);
            velocity.Actual.ShouldBe(actual);
            velocity.Predicted.ShouldBeNull();
        }

        [Fact]
        public async Task Numbers_are_shared_by_both_kinds_and_never_reused()
        {
            MlrbId id      = (await _database.CreateAsync()).Id;
            Guid   firearm = await _database.CreateFirearmAsync();
            await AddAsync(id, s_predicted);
            await AddAsync(id, new ActualVelocity(Fps(2700m), firearm));

            (await RemoveAsync(id, 2)).Value.Changed.ShouldBeTrue();
            await AddAsync(id, s_predicted);

            (await _database.LoadAsync(id)).Velocities.Select(velocity => velocity.Number).ShouldBe([1, 3]);
            (await RemoveAsync(id, 2)).Errors.ShouldHaveSingleItem().Message.ShouldContain("has no velocity 2");
        }

        [Fact]
        public async Task An_actual_velocity_links_its_firearm_in_the_same_save()
        {
            Recipe recipe  = await _database.CreateAsync();
            Guid   firearm = await _database.CreateFirearmAsync();

            await AddAsync(recipe.Id, new ActualVelocity(Fps(2700m), firearm));
            Recipe linked = await _database.LoadAsync(recipe.Id);
            linked.FirearmIds.ShouldBe([firearm]);
            linked.Version.ShouldBe(recipe.Version + 2);

            await AddAsync(recipe.Id, new ActualVelocity(Fps(2710m), firearm));
            Recipe again = await _database.LoadAsync(recipe.Id);
            again.FirearmIds.ShouldBe([firearm]);
            again.Version.ShouldBe(linked.Version + 1);
        }

        [Fact]
        public async Task A_firearm_with_another_cartridge_is_refused_unless_it_was_already_linked()
        {
            MlrbId id      = (await _database.CreateAsync()).Id;
            Guid   other   = await _database.CreateFirearmAsync("AR-15", RecipeTestDatabase.TwoTwoThree.Id);
            Guid   firearm = await _database.CreateFirearmAsync();

            await ShouldRefuseAsync(id, new ActualVelocity(Fps(2700m), other), "not chambered in exactly the same cartridge");
            await ShouldRefuseAsync(id, new ActualVelocity(Fps(2700m), Guid.CreateVersion7()), "was not found");

            await AddAsync(id, new ActualVelocity(Fps(2700m), firearm));
            await _database.ChangeCartridgeAsync(firearm, RecipeTestDatabase.TwoTwoThree.Id);
            (await AddAsync(id, new ActualVelocity(Fps(2710m), firearm))).IsSuccess.ShouldBeTrue();
        }

        [Fact]
        public async Task The_shot_date_is_the_sessions_date_or_today_and_never_in_the_future()
        {
            MlrbId         id      = (await _database.CreateAsync()).Id;
            ActualVelocity actual  = new(Fps(2700m), await _database.CreateFirearmAsync());
            Guid           session = await _database.CreateRangeSessionAsync(s_date);

            await AddAsync(id, actual);
            await AddAsync(id, actual with { RangeSessionId = session });
            await ShouldRefuseAsync(id, actual with { RangeSessionId = session, ShotDate = s_date.AddDays(1) },
                                    "is not the date of the range session, which is 2026-06-01");
            await ShouldRefuseAsync(id, actual with { ShotDate = Today.AddDays(2) }, "can't be in the future");

            (await _database.LoadAsync(id)).Velocities.Select(velocity => velocity.Actual!.ShotDate)
                                           .ShouldBe([Today, s_date]);
        }

        [Fact]
        public async Task A_range_session_that_is_unknown_deleted_or_for_another_firearm_is_refused()
        {
            MlrbId         id     = (await _database.CreateAsync()).Id;
            ActualVelocity actual = new(Fps(2700m), await _database.CreateFirearmAsync());
            await _database.CreateFirearmAsync("CZ");
            Guid other   = await _database.CreateRangeSessionAsync(s_date, "CZ");
            Guid deleted = await _database.CreateRangeSessionAsync(s_date);
            (await _database.WriteRangeSessionAsync(writer => writer.DeleteAsync(deleted, CancellationToken)))
               .IsSuccess.ShouldBeTrue();

            await ShouldRefuseAsync(id, actual with { RangeSessionId = Guid.CreateVersion7() }, "was not found");
            await ShouldRefuseAsync(id, actual with { RangeSessionId = deleted }, "was not found");
            await ShouldRefuseAsync(id, actual with { RangeSessionId = other }, "is for firearm 'CZ', not 'Tikka'");
        }

        [Fact]
        public async Task Velocities_stay_as_recorded_when_the_session_or_link_changes()
        {
            MlrbId id      = (await _database.CreateAsync()).Id;
            Guid   firearm = await _database.CreateFirearmAsync();
            await _database.CreateFirearmAsync("CZ");
            List<Guid> sessions = [];
            for (int i = 0; i < 4; i++)
            {
                sessions.Add(await _database.CreateRangeSessionAsync(s_date));
                await AddAsync(id, new ActualVelocity(Fps(2700m), firearm) { RangeSessionId = sessions[i] });
            }

            await AddAsync(id, s_predicted);
            List<RecipeVelocity> before = (await _database.LoadAsync(id)).Velocities;

            await _database.WriteRangeSessionAsync(writer => writer.DeleteAsync(sessions[1], CancellationToken));
            await ModifySessionAsync(sessions[2], s_date.AddDays(1), "Tikka");
            await ModifySessionAsync(sessions[3], s_date, "CZ");
            Recipe recipe = await _database.LoadAsync(id);
            (await _database.WriteAsync(writer => writer.UnlinkFirearmAsync(id, recipe.Version, firearm, CancellationToken)))
               .Value.Changed.ShouldBeTrue();

            recipe = await _database.LoadAsync(id);
            recipe.Velocities.ShouldBe(before);
            Result<IReadOnlyList<VelocityDetails>> details = await _database.ReadAsync(
                reader => reader.FindVelocitiesAsync(recipe, cancellationToken: CancellationToken));
            details.Value.Select(velocity => (velocity.FirearmName, velocity.RangeSession)).ShouldBe([
                ("Tikka", RangeSessionMatch.Matches),
                ("Tikka", RangeSessionMatch.Deleted),
                ("Tikka", RangeSessionMatch.Mismatched),
                ("Tikka", RangeSessionMatch.Mismatched),
                (null, RangeSessionMatch.None)
            ]);
        }

        [Fact]
        public async Task A_variant_does_not_copy_the_velocities()
        {
            MlrbId parentId = (await _database.CreateAsync()).Id;
            await AddAsync(parentId, s_predicted);
            Recipe parent = await _database.LoadAsync(parentId);
            RecipeValues values = RecipeTestDatabase.Values with
            {
                Components = RecipeTestDatabase.Values.Components with { Powder = new PowderProduct("IMR", "4895") }
            };

            Result<MlrbId> variant = await _database.WriteAsync(writer => writer.CreateVariantAsync(
                parent.Id, parent.Version, 1, "Variant", values, cancellationToken: CancellationToken));

            (await _database.LoadAsync(variant.Value)).Velocities.ShouldBeEmpty();
        }

        [Fact]
        public async Task Archived_stale_and_unknown_revision_changes_are_refused()
        {
            Recipe recipe  = await _database.CreateAsync();
            Guid   firearm = await _database.CreateFirearmAsync();
            await AddAsync(recipe.Id, s_predicted);

            (await _database.WriteAsync(writer => writer.AddPredictedVelocityAsync(
                recipe.Id, recipe.Version, s_predicted, cancellationToken: CancellationToken)))
               .Errors.ShouldHaveSingleItem().Message.ShouldContain("was changed after you opened it");
            (await AddAsync(recipe.Id, s_predicted, 2)).Errors.ShouldHaveSingleItem().Message.ShouldContain("no revision 2");
            (await AddAsync(recipe.Id, new ActualVelocity(Fps(2700m), firearm), 2))
               .Errors.ShouldHaveSingleItem().Message.ShouldContain("no revision 2");

            recipe = await _database.LoadAsync(recipe.Id);
            await _database.WriteAsync(writer => writer.ArchiveAsync(recipe.Id, recipe.Version, CancellationToken));
            (await AddAsync(recipe.Id, s_predicted)).Errors.ShouldHaveSingleItem().Message.ShouldContain("is archived");
            (await AddAsync(recipe.Id, new ActualVelocity(Fps(2700m), firearm)))
               .Errors.ShouldHaveSingleItem().Message.ShouldContain("is archived");
            (await RemoveAsync(recipe.Id, 1)).Errors.ShouldHaveSingleItem().Message.ShouldContain("is archived");
        }

        [Fact]
        public async Task Impossible_values_are_refused()
        {
            MlrbId         id     = (await _database.CreateAsync()).Id;
            ActualVelocity actual = new(Fps(2700m), await _database.CreateFirearmAsync());

            foreach ((PredictedVelocity velocity, string message) in new[]
                     {
                         (s_predicted with { Velocity = Fps(0m) }, "velocity must be greater than zero"),
                         (s_predicted with { BarrelLength = new(0m, LengthUnit.Inch) }, "barrel length must be greater"),
                         (s_predicted with { Source = " " }, "source is required")
                     })
            {
                (await AddAsync(id, velocity)).Errors.ShouldHaveSingleItem().Message.ShouldContain(message);
            }

            await ShouldRefuseAsync(id, actual with { Average = Fps(-1m) }, "velocity must be greater than zero");
            await ShouldRefuseAsync(id, actual with { BarrelLength = new(0m, LengthUnit.Inch) }, "barrel length must be");
            await ShouldRefuseAsync(id, actual with { ShotCount = 0 }, "shot count must be at least 1");
            await ShouldRefuseAsync(id, actual with { StandardDeviation = -1m }, "standard deviation can't be negative");
            await ShouldRefuseAsync(id, actual with { ExtremeSpread = -1m }, "extreme spread can't be negative");
            await ShouldRefuseAsync(id, actual with { ShotCount = 1, StandardDeviation = 0m }, "One shot has no");
            await ShouldRefuseAsync(id, actual with { ShotCount = 1, ExtremeSpread = 0m }, "One shot has no");
            await ShouldRefuseAsync(id, actual with { Humidity = -0.1m }, "humidity must be from 0 to 100");
            await ShouldRefuseAsync(id, actual with { Humidity = 100.1m }, "humidity must be from 0 to 100");
            await ShouldRefuseAsync(id, actual with { Temperature = new(-273.16m, TemperatureUnit.Celsius) }, "absolute zero");
            await ShouldRefuseAsync(id, actual with { Temperature = new(-459.68m, TemperatureUnit.Fahrenheit) },
                                    "absolute zero");

            (await _database.LoadAsync(id)).Velocities.ShouldBeEmpty();
            (await AddAsync(id, actual with
            {
                Humidity = 100m, Temperature = new(-300m, TemperatureUnit.Fahrenheit), ShotCount = 1
            })).IsSuccess.ShouldBeTrue();
        }

        static Measurement<VelocityUnit> Fps(decimal value) => new(value, VelocityUnit.FeetPerSecond);

        /// <summary>
        ///     Checks the message, and that the firearm was not linked either.
        /// </summary>
        async Task ShouldRefuseAsync(MlrbId id, ActualVelocity velocity, string message)
        {
            int version = (await _database.LoadAsync(id)).Version;
            (await AddAsync(id, velocity)).Errors.ShouldHaveSingleItem().Message.ShouldContain(message);
            (await _database.LoadAsync(id)).Version.ShouldBe(version);
        }

        async Task<Recipe> CreateRevisedAsync()
        {
            Recipe recipe = await _database.CreateAsync();
            RecipeValues values = RecipeTestDatabase.Values with
            {
                Details = RecipeTestDatabase.Values.Details with { ChargeWeight = new(24.6m, WeightUnit.Grain) }
            };
            await _database.WriteAsync(writer => writer.ReviseAsync(recipe.Id, recipe.Version, values,
                                                                    cancellationToken: CancellationToken));
            return await _database.LoadAsync(recipe.Id);
        }

        async Task<Result<RecipeChange>> AddAsync(MlrbId id, PredictedVelocity velocity, int? revision = null)
        {
            int version = (await _database.LoadAsync(id)).Version;
            return await _database.WriteAsync(writer => writer.AddPredictedVelocityAsync(
                id, version, velocity, revision, CancellationToken));
        }

        async Task<Result<RecipeChange>> AddAsync(MlrbId id, ActualVelocity velocity, int? revision = null)
        {
            int version = (await _database.LoadAsync(id)).Version;
            return await _database.WriteAsync(writer => writer.AddActualVelocityAsync(
                id, version, velocity, revision, CancellationToken));
        }

        async Task<Result<RecipeChange>> RemoveAsync(MlrbId id, int number)
        {
            int version = (await _database.LoadAsync(id)).Version;
            return await _database.WriteAsync(writer => writer.RemoveVelocityAsync(id, version, number, CancellationToken));
        }

        async Task ModifySessionAsync(Guid session, DateOnly date, string firearmName) =>
            (await _database.WriteRangeSessionAsync(writer => writer.UpdateAsync(
                new SimpleRangeSessionModifiedFromGui(session, session, session, date, "Tikka", "North Range", 5,
                                                      firearmName, "North Range", 5, null, null, DateTimeOffset.UtcNow),
                CancellationToken))).IsSuccess.ShouldBeTrue();
    }
}
