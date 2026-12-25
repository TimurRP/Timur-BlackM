using Robust.Shared.Audio;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Server._BlackM.Power;

[RegisterComponent]
public sealed partial class BlackMStandaloneAmeComponent : Component
{
    [DataField] public int Injection = 2;
    [DataField("running")] public bool InjectionEnabled;
    [DataField] public TimeSpan Period = TimeSpan.FromSeconds(10);
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer))] public TimeSpan NextPulse;
    [DataField] public SoundSpecifier PulseSound = new SoundPathSpecifier("/Audio/Machines/ame_fuelinjection.ogg");
    public TimeSpan NextDisplay;
}
