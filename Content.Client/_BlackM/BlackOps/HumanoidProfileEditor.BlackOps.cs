using System.Numerics;
using Content.Shared.Roles;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Localization;

namespace Content.Client.Lobby.UI;

public sealed partial class HumanoidProfileEditor
{
    private void AddBlackOpsRolePreviews(BoxContainer category, DepartmentPrototype department)
    {
        if (department.ID != "BlackOps")
            return;

        foreach (var id in department.Roles)
        {
            var job = _prototypeManager.Index(id);
            if (job.SetPreference)
                continue;

            var row = new BoxContainer
            {
                ToolTip = job.LocalizedDescription,
                Children =
                {
                    new TextureRect
                    {
                        Texture = _sprite.Frame0(_prototypeManager.Index(job.Icon).Icon),
                        TextureScale = new Vector2(2, 2),
                        VerticalAlignment = VAlignment.Center,
                    },
                    new Label { Text = job.LocalizedName, VerticalAlignment = VAlignment.Center },
                    new Label { Text = Loc.GetString("blackops-job-event-only"), VerticalAlignment = VAlignment.Center },
                },
            };
            category.AddChild(row);
        }
    }
}
