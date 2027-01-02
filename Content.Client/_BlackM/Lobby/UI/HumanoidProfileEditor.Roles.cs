using Content.Client._BlackM.Kovak;
using Content.Client.Message;
using Content.Client._BlackM.Lobby.Terminal;
using System.Linq;
using System.Numerics;
using Content.Client.Lobby.UI.Roles;
using Content.Shared.Preferences;
using Content.Shared.Roles;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client.Lobby.UI;

public sealed partial class HumanoidProfileEditor
{

    private readonly List<(string, RequirementsSelector)> _jobPriorities = new();

    private readonly Dictionary<string, BoxContainer> _jobCategories;

    public void RefreshKovakScenario()
    {
        RefreshJobs();
        if (Profile != null)
            SpriteView.LoadPreview(Profile, showClothes: ShowClothes.Pressed);
    }

    private void UpdateJobPriorities()
    {
        foreach (var (jobId, prioritySelector) in _jobPriorities)
        {
            var priority = Profile?.JobPriorities.GetValueOrDefault(jobId, JobPriority.Never) ?? JobPriority.Never;
            prioritySelector.Select((int)priority);
        }

        KovakEditorPreferenceWarning.Visible = KovakLobbyView.HasUnavailablePreference(_entManager, Profile);
    }

    public void RefreshJobs()
    {
        JobList.RemoveAllChildren();
        KovakEditorPreferenceWarning.SetMarkup("[color=yellow]" + Loc.GetString("blackm-kovak-profile-preferences-unavailable") + "[/color]");
        _jobCategories.Clear();
        _jobPriorities.Clear();
        var firstCategory = true;

        var departments = new List<DepartmentPrototype>();
        foreach (var department in _prototypeManager.EnumeratePrototypes<DepartmentPrototype>())
        {
            if (department.EditorHidden)
                continue;

            departments.Add(department);
        }

        departments.Sort(DepartmentUIComparer.Instance);

        var items = new[]
        {
                ("humanoid-profile-editor-job-priority-never-button", (int) JobPriority.Never),
                ("humanoid-profile-editor-job-priority-low-button", (int) JobPriority.Low),
                ("humanoid-profile-editor-job-priority-medium-button", (int) JobPriority.Medium),
                ("humanoid-profile-editor-job-priority-high-button", (int) JobPriority.High),
            };

        foreach (var department in departments)
        {
            var jobs = GetLobbyDepartmentRoles(department)
                .Where(LobbyJobs.Contains)
                .Select(jobId => _prototypeManager.Index(jobId))
                .Where(job => job.SetPreference)
                .ToArray();

            if (jobs.Length == 0)
                continue;

            var departmentName = Loc.GetString(department.Name);

            if (!_jobCategories.TryGetValue(department.ID, out var category))
            {
                category = new BoxContainer
                {
                    Orientation = LayoutOrientation.Vertical,
                    Name = department.ID,
                    ToolTip = Loc.GetString("humanoid-profile-editor-jobs-amount-in-department-tooltip",
                        ("departmentName", departmentName))
                };

                if (firstCategory)
                {
                    firstCategory = false;
                }
                else
                {
                    category.AddChild(new Control
                    {
                        MinSize = new Vector2(0, 23),
                    });
                }

                category.AddChild(new PanelContainer
                {
                    PanelOverride = new StyleBoxFlat
                    {
                        BackgroundColor = LobbyPalette.Panel,
                        BorderColor = LobbyPalette.Border,
                        BorderThickness = new Thickness(0, 0, 0, 1),
                    },
                    Children =
                        {
                            new Label
                            {
                                Text = Loc.GetString("humanoid-profile-editor-department-jobs-label",
                                    ("departmentName", departmentName)).ToUpperInvariant(),
                                StyleClasses = { Stylesheets.StyleNano.StyleClassLabelTerminalBlackM },
                                Margin = new Thickness(6f, 2f, 0, 2f)
                            }
                        }
                });

                _jobCategories[department.ID] = category;
                JobList.AddChild(category);
            }

            if (JobUIComparer.TryCreate(_prototypeManager, null, out var comparer))
                Array.Sort(jobs, comparer);

            foreach (var job in jobs)
            {
                var jobContainer = new BoxContainer()
                {
                    Orientation = LayoutOrientation.Horizontal,
                };

                var selector = new RequirementsSelector()
                {
                    Margin = new Thickness(3f, 3f, 3f, 0f),
                };

                var icon = new TextureRect
                {
                    TextureScale = new Vector2(2, 2),
                    VerticalAlignment = VAlignment.Center
                };
                var jobIcon = _prototypeManager.Index(job.Icon);
                icon.Texture = _sprite.Frame0(jobIcon.Icon);
                selector.Setup(items, job.LocalizedName, 200, job.LocalizedDescription, icon);

                if (!_requirements.IsAllowed(job, (HumanoidCharacterProfile?)_preferencesManager.Preferences?.SelectedCharacter, out var reason))
                {
                    selector.LockRequirements(reason);
                }
                else
                {
                    selector.UnlockRequirements();
                }

                selector.OnSelected += selectedPrio =>
                {
                    var selectedJobPrio = (JobPriority)selectedPrio;
                    Profile = Profile?.WithJobPriority(job.ID, selectedJobPrio);

                    foreach (var (jobId, other) in _jobPriorities)
                    {
                        if (jobId == job.ID)
                        {
                            other.Select(selectedPrio);
                            continue;
                        }

                        if (selectedJobPrio != JobPriority.High || (JobPriority)other.Selected != JobPriority.High)
                            continue;

                        other.Select((int)JobPriority.Medium);
                        Profile = Profile?.WithJobPriority(jobId, JobPriority.Medium);
                    }

                    ReloadPreview();

                    UpdateJobPriorities();
                    SetDirty();
                };

                _jobPriorities.Add((job.ID, selector));
                jobContainer.AddChild(selector);
                category.AddChild(jobContainer);
                StyleTerminalEntry(jobContainer);
            }
        }

        UpdateJobPriorities();
    }
}
