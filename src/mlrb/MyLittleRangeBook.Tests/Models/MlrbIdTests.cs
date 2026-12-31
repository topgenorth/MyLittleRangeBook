using System.Text.Json;
using MyLittleRangeBook.Persistence;
using Weasel.Core.Sequences;

namespace MyLittleRangeBook.Models
{
    public class MlrbIdTests
    {
        [Fact]
        public void Can_serialize_and_deserialize_MlrbId_via_JSON()
        {
            MlrbId id           = new();
            string json         = JsonSerializer.Serialize(id, MlrbJsonSerializerContext.Default.MlrbId);
            MlrbId deserialized = JsonSerializer.Deserialize(json, MlrbJsonSerializerContext.Default.MlrbId);

            Assert.Equal(id,          deserialized);
            Assert.Equal($"\"{id.ToGuid():D}\"", json);

            string defaultJson = JsonSerializer.Serialize(id);
            MlrbId defaultDeserialized = JsonSerializer.Deserialize<MlrbId>(defaultJson);

            Assert.Equal(json, defaultJson);
            Assert.Equal(id, defaultDeserialized);
        }

        [Fact]
        public void Can_deserialize_legacy_ULID_JSON()
        {
            const string ulidJson = "\"01AN4Z07BY79KA1307SR9X4MV3\"";
            MlrbId expected = MlrbId.FromString("01AN4Z07BY79KA1307SR9X4MV3");

            MlrbId actual = JsonSerializer.Deserialize(ulidJson, MlrbJsonSerializerContext.Default.MlrbId);

            Assert.Equal(expected, actual);
        }

        [Fact]
        public void FromEntityId_creates_a_valid_MlrbId()
        {
            MlrbId mlrbid = new();

            Assert.NotEqual(MlrbId.Empty, mlrbid);
            Assert.Equal(26, mlrbid.ToUlidString().Length);
            Assert.Equal(mlrbid.ToGuid(), (Guid)mlrbid);
            Assert.Equal(mlrbid, (MlrbId)mlrbid.ToGuid());
        }

        [Fact]
        public void IParsable_accepts_GUID_and_ULID_forms()
        {
            MlrbId expected = new();

            Assert.Equal(expected, MlrbId.Parse(expected.ToGuid().ToString(), null));
            Assert.True(MlrbId.TryParse(expected.ToUlidString(), null, out MlrbId parsed));
            Assert.Equal(expected, parsed);
        }

        [Fact]
        public void ToUlidString_uses_standard_ULID_encoding_for_GUID_bytes()
        {
            MlrbId id = new(Guid.Parse("01890f3e-7c00-7000-8000-000000000000"));

            Assert.Equal("01H47KWZ00E008000000000000", id.ToUlidString());
            Assert.Equal(id.ToGuid(), MlrbId.FromString(id.ToUlidString()).ToGuid());
        }

        [Theory]
        [InlineData("01890f3e-7c00-4000-8000-000000000000")]
        [InlineData("01890f3e-7c00-7000-0000-000000000000")]
        [InlineData("00000000-0000-0000-0000-000000000000")]
        public void Guid_constructor_rejects_non_UUID_v7_values(string guidString)
        {
            Guid guid = Guid.Parse(guidString);

            Assert.Throws<ArgumentException>(() => new MlrbId(guid));
        }

        [Fact]
        public void DateTimeOffset_is_read_from_the_GUID_v7_timestamp()
        {
            DateTimeOffset timestamp = new(2026, 12, 14, 20, 0, 0, TimeSpan.Zero);
            MlrbId id = new(Guid.CreateVersion7(timestamp));

            Assert.Equal(timestamp.ToUnixTimeMilliseconds(), id.GetDateTimeOffset().ToUnixTimeMilliseconds());
        }

        [Fact]
        public void FromString_without_a_timestamp_is_deterministic_and_returns_UUID_v7()
        {
            MlrbId first = MlrbId.FromString("repeatable");
            MlrbId second = MlrbId.FromString("repeatable");

            Assert.Equal(first, second);
            Assert.Equal('7', first.ToGuid().ToString("D")[14]);
            Assert.True("89ab".Contains(first.ToGuid().ToString("D")[19]));
            Assert.Equal(DateTimeOffset.UnixEpoch, first.GetDateTimeOffset());
        }

        [Fact]
        public void FromString_with_a_timestamp_is_deterministic_for_that_timestamp()
        {
            DateTimeOffset timestamp = new(2026, 12, 14, 20, 0, 0, TimeSpan.Zero);
            MlrbId first = MlrbId.FromString("repeatable", timestamp);
            MlrbId second = MlrbId.FromString("repeatable", timestamp);

            Assert.Equal(first, second);
            Assert.Equal(timestamp.ToUnixTimeMilliseconds(), first.GetDateTimeOffset().ToUnixTimeMilliseconds());
        }

        [Fact]
        public void MlrbId_identification_returns_existing_guid_and_generates_guid_v7_when_empty()
        {
            MlrbIdIdentification identification = new();
            ISequenceSource sequences = Substitute.For<ISequenceSource>();
            Guid existingGuid = Guid.CreateVersion7();

            Assert.Equal(existingGuid, identification.Identity(new MlrbId(existingGuid)));
            Assert.Equal(existingGuid, identification.AssignIfMissing(new MlrbId(existingGuid), sequences));

            Guid generatedGuid = identification.AssignIfMissing(MlrbId.Empty, sequences);
            Assert.NotEqual(Guid.Empty, generatedGuid);
            Assert.Equal('7', generatedGuid.ToString("D")[14]);
        }

        [Fact]
        public void EntityIds_with_same_Id_should_have_equal_MlrbId()
        {
            MlrbId   mlrbId1   = new MlrbId();

            MlrbId mlrbId2 = mlrbId1;

            Assert.Equal(mlrbId1, mlrbId2);
        }

        [Fact]
        public void Default_MlrbId_should_equal_Empty() => Assert.Equal(MlrbId.Empty, default);

        [Fact]
        public void New_MlrbId_with_no_args_should_not_be_Empty() => Assert.NotEqual(MlrbId.Empty, new MlrbId());

        [Fact]
        public void Parsing_reads_both_forms_of_an_id()
        {
            MlrbId id = new();

            foreach (string text in new[] { id.ToString(), id.ToString().ToLowerInvariant(), $" {id.ToGuid()} " })
            {
                MlrbId.TryParse(text.AsSpan(), null, out MlrbId parsed).ShouldBeTrue();
                parsed.ShouldBe(id);
                MlrbId.Parse(text.AsSpan(), null).ShouldBe(id);
                MlrbId.TryParse(text, null, out parsed).ShouldBeTrue();
                parsed.ShouldBe(id);
                MlrbId.Parse(text, null).ShouldBe(id);
            }
        }

        [Theory]
        [InlineData("")]
        [InlineData("6x45mm")]
        [InlineData("01MAYRW5B0ENA8QBVK5RWVNRH")]
        [InlineData("00000000-0000-0000-0000-000000000000")]
        [InlineData("7d444840-9dc0-41d1-b245-5ffdce74fad2")]
        public void Parsing_refuses_text_that_is_not_an_id(string text)
        {
            MlrbId.TryParse(text.AsSpan(), null, out MlrbId parsed).ShouldBeFalse();
            parsed.ShouldBe(MlrbId.Empty);
            Should.Throw<FormatException>(() => MlrbId.Parse(text.AsSpan(), null));
            MlrbId.TryParse(text, null, out parsed).ShouldBeFalse();
            parsed.ShouldBe(MlrbId.Empty);
            Should.Throw<FormatException>(() => MlrbId.Parse(text, null));
        }
    }
}