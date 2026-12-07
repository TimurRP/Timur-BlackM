using System.Numerics;
using Content.Shared._BlackM.Rappel;
using Content.Shared.Camera;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Random;
using Robust.Shared.Graphics;

namespace Content.Client._BlackM.Rappel;

public sealed partial class RappelSystem : SharedRappelSystem
{
    [Dependency] private IOverlayManager _overlay = default!;
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedCameraRecoilSystem _recoil = default!;
    [Dependency] private SharedPointLightSystem _lights = default!;

    private const float ShakeInterval = 0.035f;
    private float _shakeAccumulator;

    private readonly Dictionary<EntityUid, SpriteComponent> _hiddenSprites = new();
    private readonly List<EntityUid> _cleanup = new();

    public RappelConsoleBoundUserInterfaceState? ConsoleState;
    public EntityUid? ConsoleCamera;
    public IEye? ConsoleEye;
    public Vector2? ConsoleHover;

    public override void Initialize()
    {
        base.Initialize();
        _overlay.AddOverlay(new RappelSelfOverlay());
        _overlay.AddOverlay(new RappelRopeOverlay());
        _overlay.AddOverlay(new RappelConsoleOverlay());
    }

    public override void Shutdown()
    {
        foreach (var uid in new List<EntityUid>(_hiddenSprites.Keys))
            RestoreSprite(uid);
        ClearConsole();
        _overlay.RemoveOverlay<RappelSelfOverlay>();
        _overlay.RemoveOverlay<RappelRopeOverlay>();
        _overlay.RemoveOverlay<RappelConsoleOverlay>();
        base.Shutdown();
    }

    internal static bool IsAnimating(RappellingComponent rappel, TimeSpan now)
    {
        return rappel.LifeStage <= ComponentLifeStage.Running && !rappel.Preparing &&
            float.IsFinite(rappel.Duration) && rappel.Duration > 0f &&
            float.IsFinite(rappel.Height) &&
            GetProgress(rappel, now) < 1f;
    }

    public void ClearConsole()
    {
        ConsoleState = null;
        ConsoleCamera = null;
        ConsoleEye = null;
        ConsoleHover = null;
    }

    internal bool TryGetBody(EntityUid actor, out SpriteComponent sprite)
    {
        return _hiddenSprites.TryGetValue(actor, out sprite!) && sprite.LifeStage <= ComponentLifeStage.Running;
    }

    protected override void OnRappelShutdown(Entity<RappellingComponent> ent, ref ComponentShutdown args)
    {
        RestoreSprite(ent.Owner);
        base.OnRappelShutdown(ent, ref args);
    }

    private void RestoreSprite(EntityUid uid)
    {
        if (!_hiddenSprites.Remove(uid, out var sprite))
            return;
        if (!TerminatingOrDeleted(uid) && sprite.LifeStage <= ComponentLifeStage.Running)
            _sprite.SetVisible((uid, sprite), true);
    }

    private void UpdateCeilingBreaches(float frameTime)
    {
        _shakeAccumulator += frameTime;
        var shake = _shakeAccumulator >= ShakeInterval;
        if (shake)
            _shakeAccumulator = 0f;

        var now = Timing.CurTime;
        var local = _player.LocalEntity;
        var query = EntityQueryEnumerator<RappelCeilingBreachComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var breach, out var xform))
        {
            var elapsed = (float) (now - breach.StartTime).TotalSeconds;
            if (elapsed < 0f)
                continue;

            if (_lights.TryGetLight(uid, out var light))
            {
                var fade = Math.Clamp((breach.Duration - elapsed) / 2f, 0f, 1f);
                _lights.SetEnergy(uid, (1.2f + 4f * MathF.Exp(-elapsed * 3f)) * fade, light);
            }

            if (!shake || local is not { } player || elapsed > breach.ShakeDuration ||
                breach.ShakeDuration <= 0f || breach.ShakeRadius <= 0f)
                continue;

            var playerPos = _transform.GetMapCoordinates(player);
            var breachPos = _transform.GetMapCoordinates(uid, xform);
            if (playerPos.MapId != breachPos.MapId)
                continue;

            var distance = Vector2.Distance(playerPos.Position, breachPos.Position);
            if (distance > breach.ShakeRadius)
                continue;

            var falloff = 1f - distance / breach.ShakeRadius;
            var decay = 1f - elapsed / breach.ShakeDuration;
            var strength = breach.ShakeStrength * falloff * decay * decay * 0.25f;
            var angle = _random.NextFloat() * MathF.Tau;
            _recoil.KickCamera(player, new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * strength);
        }
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        UpdateCeilingBreaches(frameTime);
        var now = Timing.CurTime;
        _cleanup.Clear();
        foreach (var (uid, sprite) in _hiddenSprites)
        {
            if (TerminatingOrDeleted(uid) || sprite.LifeStage > ComponentLifeStage.Running ||
                !TryComp<RappellingComponent>(uid, out var rappel) || !IsAnimating(rappel, now))
                _cleanup.Add(uid);
        }
        foreach (var uid in _cleanup)
            RestoreSprite(uid);

        var query = EntityQueryEnumerator<RappellingComponent, SpriteComponent>();
        while (query.MoveNext(out var uid, out var rappel, out var sprite))
        {
            if (!IsAnimating(rappel, now) || !sprite.Visible)
                continue;

            _hiddenSprites.TryAdd(uid, sprite);
            _sprite.SetVisible((uid, sprite), false);
        }
    }
}
