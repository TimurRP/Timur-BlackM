namespace Content.Shared.Roles;

public sealed partial class DepartmentPrototype
{
    [DataField] public bool AllowsCivilianClothing { get; private set; } = true;
}
