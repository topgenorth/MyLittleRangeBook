using System.ComponentModel.DataAnnotations;
using System.Diagnostics.CodeAnalysis;
using CommunityToolkit.Mvvm.ComponentModel;
using MyLittleRangeBook.Models;
using MyLittleRangeBook.Firearms;

namespace MyLittleRangeBook.GUI
{
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)]
    [UnconditionalSuppressMessage("Trimming", "IL2112",
        Justification = "We have all needed members added via DynamicallyAccessedMembers-Attribute")]
    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "We have all needed members added via DynamicallyAccessedMembers-Attribute")]
    public partial class FirearmViewModel : ViewModelBase, ICloneable
    {
        public FirearmViewModel(FirearmTableRow firearmTableRow)
        {
            Id = firearmTableRow.Id;
            Name = firearmTableRow.Name;
            RoundsFired = firearmTableRow.RoundsFired;
            Notes = firearmTableRow.Notes;
            Modified = firearmTableRow.Modified;
            Created = firearmTableRow.Created;
        }

        public FirearmViewModel()
        {
            Id = Guid.Empty;
            Name = string.Empty;
            RoundsFired = 0;
            Modified = DateTimeOffset.UtcNow;
            Created = Modified;
        }

        public FirearmViewModel(Firearm firearm, int roundsFired, string cartridgeName = "Not assigned")
        {
            Id = firearm.Id;
            Name = firearm.Name;
            RoundsFired = roundsFired;
            Modified = firearm.Modified;
            Created = firearm.Created;
            CartridgeId = firearm.CartridgeId;
            CartridgeName = cartridgeName;
            Type = firearm.Type;
            Status = firearm.Status;
        }

        [ObservableProperty] [Required] public partial Guid Id { get; private set; }


        [ObservableProperty] [Required] [NotifyDataErrorInfo] public partial string Name { get; set; }
        [ObservableProperty] [Required] [NotifyDataErrorInfo] public partial int RoundsFired { get; set; }
        [ObservableProperty] public partial string? Notes { get; set; }
        [ObservableProperty] [Required] [NotifyDataErrorInfo] public partial DateTimeOffset Modified { get; set; }
        [ObservableProperty] [Required] [NotifyDataErrorInfo] public partial DateTimeOffset Created { get; set; }
        [ObservableProperty] public partial MlrbId CartridgeId { get; set; } = MlrbId.Empty;
        [ObservableProperty] public partial string CartridgeName { get; set; } = "Not assigned";
        [ObservableProperty] public partial FirearmType Type { get; set; } = FirearmType.Unknown;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(IsActive), nameof(IsInactive), nameof(ChangeStatusText))]
        public partial FirearmStatus Status { get; set; } = FirearmStatus.Active;

        public bool IsActive => Status == FirearmStatus.Active;

        public bool IsInactive => !IsActive;

        /// <summary>
        ///     What the command that changes the status will do to this firearm.
        /// </summary>
        public string ChangeStatusText => IsActive ? "Mark inactive" : "Mark active";

        public string DetailsText => $"{(Type == FirearmType.Unknown ? "Type not assigned" : Type)} · {CartridgeName}";

        internal void SetId(Guid id) => Id = id;

        partial void OnCartridgeNameChanged(string value) => OnPropertyChanged(nameof(DetailsText));

        partial void OnTypeChanged(FirearmType value) => OnPropertyChanged(nameof(DetailsText));

        public object Clone()
        {
            return MemberwiseClone();
        }

        public FirearmTableRow ToFirearm()
        {
            return new FirearmTableRow { Modified = Modified, Created = Created, Name = Name, RoundsFired = RoundsFired, Notes = Notes };
        }

        public FirearmViewModel CloneFirearmViewModel()
        {
            return (FirearmViewModel)Clone();
        }
    }
}
