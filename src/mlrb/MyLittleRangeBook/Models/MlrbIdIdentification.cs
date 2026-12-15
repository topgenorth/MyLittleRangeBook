using Weasel.Core.Identity;
using Weasel.Core.Sequences;

namespace MyLittleRangeBook.Models
{
    public sealed class MlrbIdIdentification : IIdentification<MlrbId, Guid>
    {
        public Guid Identity(MlrbId document) => document.ToGuid();

        public Guid AssignIfMissing(MlrbId document, ISequenceSource sequences) =>
            document == MlrbId.Empty ? Guid.CreateVersion7() : document.ToGuid();
    }
}
