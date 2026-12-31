using System.Text.Json.Serialization;

namespace MyLittleRangeBook.Models
{
    /// <summary>
    ///     A unique ID backed by a UUID version 7 and displayed as a ULID.
    /// </summary>
    [JsonConverter(typeof(MlrbIdJsonConverter))]
    public readonly record struct MlrbId : IComparable<MlrbId>, IEquatable<MlrbId>, ISpanParsable<MlrbId>
    {
        const string ULID_ALPHABET = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";

        public static readonly MlrbId Empty = default;

        readonly Guid _id;

        public MlrbId() : this(Guid.CreateVersion7()) { }

        public MlrbId(Guid guid) : this(guid, allowLegacyUlid: false) { }

        public MlrbId(DateTimeOffset dto) : this(Guid.CreateVersion7(dto)) { }

        public MlrbId(byte[] sha256, DateTimeOffset? utcNow = null)
            : this(CreateDeterministicVersion7(sha256, utcNow ?? DateTimeOffset.UtcNow)) { }

        public Guid Value => _id;

        public DateTime GetDateTimeLocal() => GetDateTimeOffset().ToLocalTime().DateTime;

        public DateTimeOffset GetDateTimeOffset() =>
            System.DateTimeOffset.FromUnixTimeMilliseconds(GetUnixMilliseconds(_id));

        public int             CompareTo(MlrbId other) => _id.CompareTo(other._id);

        /// <summary>
        ///     Creates a new <see cref="MlrbId" /> instance based on a given <see cref="DateOnly" /> value.
        /// </summary>
        public static MlrbId From(DateOnly dateOnly, TimeOnly? timeOnly = null, TimeZoneInfo? timeZone = null)
        {
            if (dateOnly == default)
            {
                return Empty;
            }

            timeZone ??= TimeZoneInfo.Local;
            TimeOnly time = timeOnly ?? TimeOnly.FromDateTime(DateTime.Now);
            DateTime dt   = dateOnly.ToDateTime(time);

            if (timeZone.IsInvalidTime(dt))
            {
                dt = dt.AddHours(1);
            }

            TimeSpan offset = timeZone.GetUtcOffset(dt);
            return new MlrbId(new DateTimeOffset(dt, offset));
        }

        /// <summary>
        ///     Creates an instance of <see cref="MlrbId" /> from the specified <see cref="DateTime" />.
        /// </summary>
        public static MlrbId From(DateTime dateTime) => new(new DateTimeOffset(dateTime));

        /// <summary>
        ///     Parses a ULID or GUID string into an <see cref="MlrbId" />. Other strings are converted into
        ///     deterministic IDs using their SHA-256 hash.
        /// </summary>
        public static MlrbId FromString(string? stringValue, DateTimeOffset? dateTimeOffset = null)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(stringValue);
            if (TryParseUlid(stringValue, out Guid parsedGuid))
            {
                return new MlrbId(parsedGuid, allowLegacyUlid: true);
            }

            if (Guid.TryParse(stringValue, out parsedGuid))
            {
                if (parsedGuid == Guid.Empty)
                {
                    return Empty;
                }

                return new MlrbId(parsedGuid);
            }

            return DeterministicUlid.MlrbIdFromString(stringValue, null, dateTimeOffset);
        }

        /// <summary>
        ///     Wraps the GUID of an existing entity, which may predate the UUID version 7 requirement.
        /// </summary>
        internal static MlrbId FromExistingGuid(Guid guid) => new(guid, allowLegacyUlid: true);

        public Guid ToGuid() => _id;

        /// <inheritdoc cref="TryParse(ReadOnlySpan{char}, IFormatProvider?, out MlrbId)" />
        public static MlrbId Parse(string s, IFormatProvider? provider) => Parse(s.AsSpan(), provider);

        /// <inheritdoc cref="TryParse(ReadOnlySpan{char}, IFormatProvider?, out MlrbId)" />
        public static bool TryParse(string? s, IFormatProvider? provider, out MlrbId result) =>
            TryParse(s.AsSpan(), provider, out result);

        /// <inheritdoc cref="TryParse(ReadOnlySpan{char}, IFormatProvider?, out MlrbId)" />
        public static MlrbId Parse(ReadOnlySpan<char> s, IFormatProvider? provider) =>
            TryParse(s, provider, out MlrbId result)
                ? result
                : throw new FormatException("The text is not a ULID or a UUID version 7.");

        /// <summary>
        ///     Parses a ULID or GUID, and refuses anything else. Unlike <see cref="FromString" />, this never makes an ID
        ///     out of other text, so a mistyped command option is refused. ConsoleAppFramework only parses options of
        ///     this type because it is <see cref="ISpanParsable{TSelf}" />.
        /// </summary>
        public static bool TryParse(ReadOnlySpan<char> s, IFormatProvider? provider, out MlrbId result)
        {
            s = s.Trim();
            if (TryParseUlid(s, out Guid guid))
            {
                result = new MlrbId(guid, allowLegacyUlid: true);
                return true;
            }

            bool isValid = Guid.TryParse(s, out guid) && IsUuidVersion7(guid);
            result = isValid ? new MlrbId(guid) : Empty;
            return isValid;
        }

        public string ToUlidString()
        {
            Span<byte> bytes = stackalloc byte[16];
            _id.TryWriteBytes(bytes, bigEndian: true, out _);

            Span<char> characters = stackalloc char[26];
            for (int i = 0; i < characters.Length; i++)
            {
                int value = 0;
                for (int bit = 0; bit < 5; bit++)
                {
                    int sourceBit = i * 5 + bit - 2;
                    value <<= 1;
                    if (sourceBit is >= 0 and < 128)
                    {
                        value |= (bytes[sourceBit / 8] >> (7 - sourceBit % 8)) & 1;
                    }
                }

                characters[i] = ULID_ALPHABET[value];
            }

            return new string(characters);
        }

        public byte[] ToByteArray() => _id.ToByteArray(bigEndian: true);

        public override string ToString() => ToUlidString();

        public static explicit operator Guid(MlrbId id) => id.ToGuid();

        public static explicit operator MlrbId(Guid guid) => new(guid);

        MlrbId(Guid guid, bool allowLegacyUlid)
        {
            if (!allowLegacyUlid && !IsUuidVersion7(guid))
            {
                throw new ArgumentException("GUID must be a valid UUID version 7.", nameof(guid));
            }

            _id = guid;
        }

        static bool IsUuidVersion7(Guid guid)
        {
            Span<byte> bytes = stackalloc byte[16];
            guid.TryWriteBytes(bytes, bigEndian: true, out _);

            return (bytes[6] & 0xF0) == 0x70 && (bytes[8] & 0xC0) == 0x80;
        }

        static Guid CreateDeterministicVersion7(byte[] entropy, DateTimeOffset timestamp)
        {
            ArgumentNullException.ThrowIfNull(entropy);
            if (entropy.Length < 16)
            {
                throw new ArgumentException("At least 16 bytes of entropy are required.", nameof(entropy));
            }

            long unixMilliseconds = timestamp.ToUnixTimeMilliseconds();
            if (unixMilliseconds is < 0 or > 0xFFFFFFFFFFFF)
            {
                throw new ArgumentOutOfRangeException(nameof(timestamp), "UUID version 7 timestamps must fit in 48 bits.");
            }

            Span<byte> bytes = stackalloc byte[16];
            entropy.AsSpan(0, 16).CopyTo(bytes);
            bytes[0] = (byte)(unixMilliseconds >> 40);
            bytes[1] = (byte)(unixMilliseconds >> 32);
            bytes[2] = (byte)(unixMilliseconds >> 24);
            bytes[3] = (byte)(unixMilliseconds >> 16);
            bytes[4] = (byte)(unixMilliseconds >> 8);
            bytes[5] = (byte)unixMilliseconds;
            bytes[6] = (byte)((bytes[6] & 0x0F) | 0x70);
            bytes[8] = (byte)((bytes[8] & 0x3F) | 0x80);
            return new Guid(bytes, bigEndian: true);
        }

        static long GetUnixMilliseconds(Guid guid)
        {
            Span<byte> bytes = stackalloc byte[16];
            guid.TryWriteBytes(bytes, bigEndian: true, out _);

            long unixMilliseconds = 0;
            for (int i = 0; i < 6; i++)
            {
                unixMilliseconds = (unixMilliseconds << 8) | bytes[i];
            }

            return unixMilliseconds;
        }

        static bool TryParseUlid(ReadOnlySpan<char> value, out Guid guid)
        {
            guid = Guid.Empty;
            if (value.Length != 26)
            {
                return false;
            }

            Span<byte> bytes = stackalloc byte[16];
            for (int i = 0; i < value.Length; i++)
            {
                int ulidDigit = ULID_ALPHABET.IndexOf(char.ToUpperInvariant(value[i]));
                if (ulidDigit < 0 || (i == 0 && ulidDigit > 7))
                {
                    return false;
                }

                for (int bit = 0; bit < 5; bit++)
                {
                    int destinationBit = i * 5 + bit - 2;
                    if (destinationBit >= 0 && (ulidDigit & (1 << (4 - bit))) != 0)
                    {
                        bytes[destinationBit / 8] |= (byte)(1 << (7 - destinationBit % 8));
                    }
                }
            }

            guid = new Guid(bytes, bigEndian: true);
            return true;
        }
    }
}
