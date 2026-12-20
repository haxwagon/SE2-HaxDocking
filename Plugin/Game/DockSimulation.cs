using Hax.Docking;
using Keen.Game2.Simulation;
using Keen.Game2.Simulation.GameSystems.Identities;
using Keen.Game2.Simulation.GameSystems.Permissions;
using Keen.Game2.Simulation.Utils;
using Keen.Game2.Simulation.WorldObjects.CubeBlocks;
using Keen.Game2.Simulation.WorldObjects.CubeGrids.Physicss;
using Keen.VRage.Core.Game.Components;
using Keen.VRage.Core.Game.GameSystems.GameTimes;
using Keen.VRage.Core.Game.Systems;
using Keen.VRage.Core.Game.Utils;
using Keen.VRage.DCS.Components;
using Keen.VRage.Multiplayer;
using Keen.VRage.Multiplayer.Replications.InProcess;
using Keen.VRage.Multiplayer.SecureIds;
using SE2Core;

namespace HaxDocking.Game;

internal sealed partial class Instruments
{
    long lastStep=-1;
    static bool Authorized(Session server,CubeBlockComponent block)
    {
        var parts=server.SessionComponents.Components;
        var ids=parts.OfType<IdentitiesSessionComponent>().SingleOrDefault();
        var player=server.TryGet<IInProcessClientProvider>();
        return ids!=null && player!=null && ids.LocalIdentity.IsValid() &&
            ids.TryGetClientFromIdentity(ids.LocalIdentity)==player.LocalClientId &&
            !ids.GetClientIds().Any(id=>id!=player.LocalClientId) &&
            parts.OfType<PermissionsSessionComponent>().SingleOrDefault()?.IsOwner(block.Grid.Entity,ids.LocalIdentity)==true;
    }

    // Hooks serializes these two scene callbacks with input and display. Cross-scene
    // entity references are opaque until checked on the receiving simulation thread.
    internal void ClientStep()
    {
        RestoreClient();
        foreach(var dock in docks)
        {
            if(dock.Retiring){
                dock.ClientShape?.Detach();
                dock.ClientShape=null;
                continue;
            }
            if(!Valid(dock.Block))continue;
            var drive=dock.Drive;
            try{
                if((dock.SecureId==null || dock.SecureMiss) && dock.ServerEntity==null){
                    var pairs=Session.SessionComponents.Components.OfType<IInProcessReplicationPairingProvider>().FirstOrDefault();
                    if(pairs!=null)dock.ServerEntity=pairs.GetPairedObject(dock.ClientEntity);
                    dock.Paired=true;
                }
                if(dock.ServerShape is not {Alive:true})continue;
                if(dock.ClientShape is not {Alive:true} && dock.Block.Grid.Entity.TryGet<GridPhysicsComponent>()!=null){
                    if(!drive.Moving && !drive.Cycling && (drive.Pose==default || dock.ClientMountAttempts<0))continue;
                    if(Environment.TickCount64<dock.RetryMount)continue;
                    dock.ClientMountAttempts=Math.Max(0,dock.ClientMountAttempts);
                    dock.ClientShape=DockCollider.Mount(Session,dock.Block,dock.Index,Rig(dock.Index&~1));
                    dock.ClientMountAttempts=0;
                }
                dock.ClientShape?.CheckSleeve(drive.Moving,"Client");
                if(dock.ClientShape?.Checking==true)continue;
                if(dock.ClientShape!=null && !dock.ClientShape.Move(drive.Pose,false))
                    throw new InvalidOperationException("Client collision unavailable");
                if(!drive.Moving && !drive.Cycling && drive.Pose==default){
                    // A stopped command can immediately be reversed. Keep the
                    // mounted collider alive until block removal like a piston.
                    dock.ClientShape=null;
                }
            }catch(DockCollider.PendingMountException){
                dock.ClientMountAttempts=Math.Clamp(dock.ClientMountAttempts+1,1,10);
                dock.RetryMount=Environment.TickCount64+100*dock.ClientMountAttempts;
            }catch(Exception ex){
                dock.ClientMountAttempts=-1;
                dock.Paired=true;
                Fault(dock,"Client physics unavailable",ex);
            }
        }
    }

    internal void ServerStep(Session server)
    {
        if(server.TryGet<ILoadingPhase>()?.SyncLoading==true)return;
        var clock=server.Get<IGameTime>();
        if(clock.DeltaTime!=UpdateTime.TIME_PER_FRAME || clock.FrameTime.Ticks<=lastStep)return;
        lastStep=clock.FrameTime.Ticks;
        var ids=server.SessionComponents.Components.OfType<SinglePlayerSecureEntityIdsSessionComponent>().SingleOrDefault();
        if(ids==null)return;
        RestoreServer(server);
        if(docks.Count==0)return;
        GetWindowThreadProcessId(GetForegroundWindow(),out var pid);
        foreach(var dock in docks)
        {
            var drive=dock.Drive;
            Entity? publish=null;
            try{
                if(!dock.Retiring && dock.ServerEntity==null && dock.SecureId is {} id){
                    dock.ServerEntity=ids.TryGetEntity(id,null);
                    if(dock.ServerEntity==null)dock.SecureMiss=true;
                }
                if(dock.ServerEntity is {} candidate && candidate.Scene==server.Scene &&
                    server.Scene.IsEntityAlive(candidate.DEntity)){
                    if(restoring.Contains(candidate))continue;
                    if(dock.Retiring){
                        if(candidate.TryGet<CubeBlockComponent>() is { BuildProgress:<1 })
                            DockPersistence.ResetIncomplete(candidate,dock.Index);
                    }else publish=candidate;
                }
                if(dock.Retiring || (!drive.Moving && !drive.Cycling && drive.Pose==default)){
                    if(dock.ClientShape==null && dock.ServerShape is {} old){
                        if(dock.Retiring)old.Detach();
                        dock.ServerShape=null;
                        dock.Captured=false;
                    }
                    continue;
                }
                if(pid!=Environment.ProcessId){dock.ReturnHome=false;drive.Stop();continue;}
                if(!dock.Paired && dock.ServerEntity==null)continue;
                if(dock.ServerEntity is not {} entity || entity.Scene!=server.Scene ||
                    !server.Scene.IsEntityAlive(entity.DEntity) || entity.TryGet<CubeBlockComponent>() is not {} block ||
                    !Valid(server,block) || DockVisual.Identify(block)!=dock.Index || block.BuildProgress<1){
                    Fault(dock,"Dock no longer available");continue;
                }
                if(dock.ServerShape is {Alive:true} shape){
                    dock.Captured=shape.Captured;
                    shape.CheckSleeve(drive.Moving,"Server");
                }
                if(dock.ClientMountAttempts>0 || dock.ServerShape?.Checking==true || dock.ClientShape?.Checking==true)continue;
                if(!drive.Moving && !drive.Cycling)continue;
                if(!Authorized(server,block)){Fault(dock,"Use a dock on a grid you own");continue;}
                if(block is not PowerableBlockComponent {Functional:true,Enabled:true,Supplied:true}){
                    Fault(dock,"Complete and power the dock");continue;
                }
                if(dock.ServerShape is not {Alive:true}){
                    dock.ServerShape=DockCollider.Mount(server,block,dock.Index,Rig(dock.Index&~1));
                    dock.Captured=dock.ServerShape.Captured;
                    // Let the client register its copy before committing travel.
                    continue;
                }
                if(dock.Captured && drive.Moving){
                    Fault(dock,"Arm held during alignment or lock");continue;
                }
                if(!drive.TryAdvance(clock.DeltaTime.TotalSeconds,dock.Captured,p=>dock.ServerShape.Move(p,true)))
                    Fault(dock,dock.ServerShape.Blocker);
                else {
                    dock.Fault="";
                    if(dock.ReturnHome && !drive.Cycling && drive.Closed==0){
                        dock.ReturnHome=false;
                        drive.Go(0,dock.Captured);
                    }
                }
            }catch(Exception ex){Fault(dock,"Drive stopped · check dock log",ex);}
            finally{if(publish!=null)DockPersistence.Publish(publish,dock);}
        }
    }

    void Fault(DockVisual dock,string message,Exception? error=null)
    {
        dock.Drive.Stop();
        dock.ReturnHome=false;
        if(dock.Fault!=message){
            Log.Write(message+(error==null?"":" · "+error));
            Notice(message);
        }
        dock.Fault=message;
    }
}
