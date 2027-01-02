using Content.Shared._BlackM.Zombies;
using Content.Shared.DeviceNetwork.Events;
using Content.Shared.Medical.SuitSensors;

#pragma warning disable IDE0130
namespace Content.Server.Medical.CrewMonitoring;

public sealed partial class CrewMonitoringServerSystem
{
    [SubscribeLocalEvent]
    private void OnBeforeXenSensorPacket(Entity<CrewMonitoringServerComponent> ent, ref BeforePacketSentEvent args)
    {
        if (TryComp<SuitSensorComponent>(args.Sender, out var sensor) &&
            HasComp<XenInfectedVisualsComponent>(sensor.User))
            args.Cancelled = true;
    }

    [SubscribeLocalEvent]
    private void OnXenInfectedInit(Entity<XenInfectedVisualsComponent> ent, ref ComponentInit args)
    {
        var owner = GetNetEntity(ent.Owner);
        var servers = EntityQueryEnumerator<CrewMonitoringServerComponent>();
        while (servers.MoveNext(out _, out var server))
        {
            foreach (var (address, status) in server.SensorStatus)
            {
                if (status.OwnerUid == owner)
                    server.SensorStatus.Remove(address);
            }
        }
    }
}
