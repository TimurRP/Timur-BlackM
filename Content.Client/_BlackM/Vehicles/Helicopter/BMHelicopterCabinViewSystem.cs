using System.Numerics;
using CameraEye = Robust.Shared.Graphics.Eye;
using Content.Client.Graphics;
using Content.Shared._BlackM.Vehicles.Helicopter;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Shared.Enums;
using Robust.Shared.Graphics;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._BlackM.Vehicles.Helicopter;

public sealed partial class BMHelicopterCabinViewSystem : EntitySystem
{
    [Dependency] private IOverlayManager _overlayManager = default!;
    [Dependency] private IUserInterfaceManager _ui = default!;
    [Dependency] private IClyde _clyde = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SpriteSystem _sprite = default!;

    private static readonly TimeSpan ReleaseAfter = TimeSpan.FromSeconds(5);

    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(0.5);

    private static readonly TimeSpan StaleTimeout = TimeSpan.FromSeconds(2);

    private static readonly Vector2 CabinCenter = new(0.5f, 0.5f);

    private BMHelicopterCabinOverlay _overlay = default!;
    private CabinRenderControl _control = default!;

    private IClydeViewport? _outside;
    private CameraEye? _outsideEye;
    private Vector2i _outsideSize;
    private Vector2 _outsideScale;
    private TimeSpan _lastRendered;
    private TimeSpan _disabledUntil;
    private bool _loggedRenderError;

    private bool _hasRequest;
    private TimeSpan _requestTime;
    private EntityUid _requestHeli;
    private Vector2i _requestSize;
    private Vector2 _requestScale;
    private Vector2 _requestCabinPoint;
    private Angle _requestRotation;
    private Vector2 _requestZoom;
    private bool _requestFov;

    public override void Initialize()
    {
        base.Initialize();

        _overlay = new BMHelicopterCabinOverlay(this);
        _overlayManager.AddOverlay(_overlay);

        _control = new CabinRenderControl(this);
        _ui.RootControl.AddChild(_control);
    }

    public override void Shutdown()
    {
        base.Shutdown();

        _overlayManager.RemoveOverlay(_overlay);
        _ui.RootControl.RemoveChild(_control);
        ReleaseOutside();
    }

    internal Texture? GetOutsideTexture(Vector2i size)
    {
        if (_outside == null || _outsideSize != size)
            return null;

        if (_timing.RealTime - _lastRendered > StaleTimeout)
            return null;

        return _outside.RenderTarget.Texture;
    }

    internal void Request(EntityUid heli, Vector2i size, Vector2 renderScale, Vector2 cabinPoint, Angle rotation, Vector2 zoom, bool drawFov)
    {
        _hasRequest = true;
        _requestTime = _timing.RealTime;
        _requestHeli = heli;
        _requestSize = size;
        _requestScale = renderScale;
        _requestCabinPoint = cabinPoint;
        _requestRotation = rotation;
        _requestZoom = zoom;
        _requestFov = drawFov;
    }

    internal bool TryGetInteriorGrid(MapId map, out EntityUid interiorGrid)
    {
        interiorGrid = default;
        if (map == MapId.Nullspace)
            return false;

        var query = EntityQueryEnumerator<BMHelicopterInteriorComponent, MapGridComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out _, out var xform))
        {
            if (xform.MapID != map)
                continue;

            interiorGrid = uid;
            return true;
        }

        return false;
    }

    internal bool TryGetHelicopterForInterior(MapId map, out EntityUid interiorGrid, out EntityUid heli, out BMHelicopterComponent heliComp)
    {
        interiorGrid = default;
        heli = default;
        heliComp = default!;

        if (map == MapId.Nullspace)
            return false;

        var query = EntityQueryEnumerator<BMHelicopterInteriorComponent, MapGridComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var interior, out _, out var xform))
        {
            if (xform.MapID != map || interior.Helicopter is not { } heliUid)
                continue;

            if (!TryComp(heliUid, out BMHelicopterComponent? comp) || TerminatingOrDeleted(heliUid))
                return false;

            var heliMap = Transform(heliUid).MapID;
            if (heliMap == MapId.Nullspace || heliMap == map)
                return false;

            interiorGrid = uid;
            heli = heliUid;
            heliComp = comp;
            return true;
        }

        return false;
    }

    internal void RenderOutside()
    {
        var now = _timing.RealTime;
        if (now < _disabledUntil)
            return;

        if (!_hasRequest || now - _requestTime > RequestTimeout)
        {
            if (_outside != null && now - _requestTime > ReleaseAfter)
                ReleaseOutside();
            return;
        }

        var heli = _requestHeli;
        if (TerminatingOrDeleted(heli) || !TryComp<BMHelicopterComponent>(heli, out var heliComp))
            return;

        var heliXform = Transform(heli);
        if (heliXform.MapID == MapId.Nullspace)
            return;

        if (_requestSize.X <= 0 || _requestSize.Y <= 0)
            return;

        if (_outside == null || _outsideSize != _requestSize || _outsideScale != _requestScale)
        {
            ReleaseOutside();
            _outside = _clyde.CreateViewport(_requestSize, new TextureSampleParameters { Filter = false });
            _outside.RenderScale = _requestScale;
            _outsideSize = _requestSize;
            _outsideScale = _requestScale;
        }

        _outsideEye ??= new CameraEye();

        var (heliPos, heliRot) = _transform.GetWorldPositionRotation(heliXform);

        var cabinToWorld = heliRot + new Angle(Math.PI);
        var k = Math.Max(0.1f, SharedBMHelicopterSystem.GetCabinZoom(heliComp, _timing.CurTime));

        var offset = cabinToWorld.RotateVec((_requestCabinPoint - CabinCenter) * k);
        var pos = heliPos + offset;
        if (float.IsNaN(pos.X) || float.IsNaN(pos.Y))
            return;

        _outsideEye.Position = new MapCoordinates(pos, heliXform.MapID);
        _outsideEye.Offset = Vector2.Zero;
        _outsideEye.Rotation = _requestRotation - cabinToWorld;
        _outsideEye.Zoom = _requestZoom * k;
        _outsideEye.DrawLight = true;
        _outsideEye.DrawFov = false;
        _outside.Eye = _outsideEye;

        var hidSprite = false;
        TryComp<SpriteComponent>(heli, out var sprite);
        try
        {
            if (sprite != null && sprite.Visible)
            {
                _sprite.SetVisible((heli, sprite), false);
                hidSprite = true;
            }

            _outside.Render();
            _lastRendered = now;
        }
        finally
        {
            if (hidSprite && sprite != null && !TerminatingOrDeleted(heli))
                _sprite.SetVisible((heli, sprite), true);
        }
    }

    private void OnRenderFailed(Exception e)
    {
        if (!_loggedRenderError)
        {
            Log.Error($"Cabin outside render failed: {e}");
            _loggedRenderError = true;
        }

        ReleaseOutside();
        _disabledUntil = _timing.RealTime + TimeSpan.FromSeconds(2);
    }

    private void ReleaseOutside()
    {
        _outside?.Dispose();
        _outside = null;
        _outsideSize = default;
        _outsideScale = default;
        _hasRequest = false;
    }

    private sealed class CabinRenderControl : Control
    {
        private readonly BMHelicopterCabinViewSystem _system;

        public CabinRenderControl(BMHelicopterCabinViewSystem system)
        {
            _system = system;
            MouseFilter = MouseFilterMode.Ignore;
            HorizontalAlignment = HAlignment.Left;
            VerticalAlignment = VAlignment.Top;
            SetSize = new Vector2(1, 1);
        }

        protected override void Draw(DrawingHandleScreen handle)
        {
            base.Draw(handle);

            try
            {
                _system.RenderOutside();
            }
            catch (Exception e)
            {
                _system.OnRenderFailed(e);
            }
        }
    }
}

public sealed partial class BMHelicopterCabinOverlay : Overlay
{
    private static readonly ProtoId<ShaderPrototype> StencilMaskShader = "StencilMask";
    private static readonly ProtoId<ShaderPrototype> StencilDrawShader = "StencilDraw";

    [Dependency] private IEntityManager _entManager = default!;
    [Dependency] private IEyeManager _eyeManager = default!;
    [Dependency] private IClyde _clyde = default!;
    [Dependency] private IPrototypeManager _proto = default!;

    private const string TextureDir = "/Textures/_BlackM/Effects/helicopter_cabin/";
    private static readonly Box2 HullBox = new(-1.75f, -10f, 2.75f, 3.5f);
    private static readonly Vector2 RotorMast = new(0.5f, -1.13f);
    private const float RotorRadius = 6f;

    private static readonly Color FallbackGround = Color.FromHex("#23281f");
    private const float RotorSpeed = 21f;
    private const float RotorAlpha = 0.55f;

    [Dependency] private IResourceCache _cache = default!;
    [Dependency] private IGameTiming _timing = default!;

    private readonly BMHelicopterCabinViewSystem _system;
    private readonly OverlayResourceCache<CachedResources> _resources = new();
    private readonly Dictionary<string, Texture?> _textures = new();
    private float _rotorAngle;
    private TimeSpan _lastDraw;

    public override OverlaySpace Space => OverlaySpace.WorldSpace;

    public BMHelicopterCabinOverlay(BMHelicopterCabinViewSystem system)
    {
        IoCManager.InjectDependencies(this);
        _system = system;
        ZIndex = -100;
    }

    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        if (args.Viewport.Eye == null || args.Viewport.Eye != _eyeManager.CurrentEye)
            return false;

        return _system.TryGetInteriorGrid(args.MapId, out _);
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (args.Viewport.Eye is not { } eye)
            return;

        if (!_system.TryGetInteriorGrid(args.MapId, out var grid))
            return;

        if (!_entManager.TryGetComponent(grid, out MapGridComponent? gridComp))
            return;

        Texture? texture = null;
        if (_system.TryGetHelicopterForInterior(args.MapId, out var heliGrid, out var heli, out _) && heliGrid == grid)
        {
            var cabinPoint = WorldToGridLocal(grid, eye.Position.Position + eye.Offset);
            _system.Request(heli,
                args.Viewport.Size,
                args.Viewport.RenderScale,
                cabinPoint,
                eye.Rotation + GetGridRotation(grid),
                eye.Zoom,
                eye.DrawFov);

            texture = _system.GetOutsideTexture(args.Viewport.Size);
        }

        var handle = args.WorldHandle;
        var xforms = _entManager.System<SharedTransformSystem>();
        var gridMatrix = xforms.GetWorldMatrix(grid);

        DrawOutside(args, handle, texture, grid, gridComp, gridMatrix);

        handle.UseShader(null);
        handle.SetTransform(gridMatrix);

        DrawRotor(handle, grid, gridMatrix);
        handle.SetTransform(Matrix3x2.Identity);
    }

    private void DrawOutside(in OverlayDrawArgs args, DrawingHandleWorld handle, Texture? texture, EntityUid grid, MapGridComponent gridComp, Matrix3x2 gridMatrix)
    {
        var res = _resources.GetForViewport(args.Viewport, static _ => new CachedResources());
        if (res.Stencil?.Texture.Size != args.Viewport.Size)
        {
            res.Stencil?.Dispose();
            res.Stencil = _clyde.CreateRenderTarget(args.Viewport.Size,
                new RenderTargetFormatParameters(RenderTargetColorFormat.Rgba8Srgb),
                name: "bm-heli-cabin-stencil");
        }

        var invMatrix = args.Viewport.GetWorldToLocalMatrix();
        var matrix = Matrix3x2.Multiply(gridMatrix, invMatrix);
        var hullMask = GetTexture("hull_mask.png");

        handle.RenderInRenderTarget(res.Stencil, () =>
        {
            handle.SetTransform(matrix);
            if (hullMask == null)
            {
                handle.DrawRect(gridComp.LocalAABB, Color.White);
                return;
            }

            handle.DrawTextureRect(hullMask, HullBox);
        }, Color.Transparent);

        handle.SetTransform(Matrix3x2.Identity);
        handle.UseShader(_proto.Index(StencilMaskShader).Instance());
        handle.DrawTextureRect(res.Stencil.Texture, args.WorldBounds);

        handle.UseShader(_proto.Index(StencilDrawShader).Instance());
        if (texture != null)
            handle.DrawTextureRect(texture, args.WorldBounds);
        else
            handle.DrawRect(args.WorldAABB, FallbackGround);

        handle.UseShader(null);
        handle.SetTransform(Matrix3x2.Identity);
    }

    private void DrawRotor(DrawingHandleWorld handle, EntityUid grid, Matrix3x2 gridMatrix)
    {
        var now = _timing.RealTime;
        var dt = (float) Math.Clamp((now - _lastDraw).TotalSeconds, 0, 0.1);
        _lastDraw = now;

        if (!_entManager.TryGetComponent(grid, out BMHelicopterInteriorComponent? interior)
            || GetTexture("rotor.png") is not { } rotor)
        {
            return;
        }

        var spin = SharedBMHelicopterSystem.GetRotor(interior.State, interior.StateStart, null, _timing.CurTime);
        if (!float.IsFinite(spin) || spin <= 0.01f)
            return;

        _rotorAngle = (_rotorAngle + spin * RotorSpeed * dt) % MathF.Tau;
        var local = Matrix3Helpers.CreateTransform(RotorMast, new Angle(_rotorAngle));
        handle.SetTransform(Matrix3x2.Multiply(local, gridMatrix));
        handle.DrawTextureRect(rotor,
            new Box2(-RotorRadius, -RotorRadius, RotorRadius, RotorRadius),
            Color.White.WithAlpha(RotorAlpha * Math.Clamp(spin * 1.4f, 0f, 1f)));
        handle.SetTransform(gridMatrix);
    }

    private Texture? GetTexture(string name)
    {
        if (_textures.TryGetValue(name, out var cached))
            return cached;

        var texture = _cache.TryGetResource<TextureResource>(TextureDir + name, out var res) ? res.Texture : null;
        _textures[name] = texture;
        return texture;
    }

    private Vector2 WorldToGridLocal(EntityUid grid, Vector2 world)
    {
        var xforms = _entManager.System<SharedTransformSystem>();
        var inv = xforms.GetInvWorldMatrix(grid);
        return Vector2.Transform(world, inv);
    }

    private Angle GetGridRotation(EntityUid grid)
    {
        return _entManager.System<SharedTransformSystem>().GetWorldRotation(grid);
    }

    protected override void DisposeBehavior()
    {
        _resources.Dispose();
        base.DisposeBehavior();
    }

    private sealed class CachedResources : IDisposable
    {
        public IRenderTexture? Stencil;

        public void Dispose()
        {
            Stencil?.Dispose();
        }
    }
}
