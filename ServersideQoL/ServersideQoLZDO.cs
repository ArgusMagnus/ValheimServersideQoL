using ServersideQoL.Utilities;
using System.Diagnostics;
using UnityEngine;

namespace ServersideQoL;

public sealed partial class ServersideQoLZDO(ZDO zdo) : IEquatable<ServersideQoLZDO>
{
  static readonly Dictionary<int, IReadOnlyList<Processor>> __processors = [];
  static readonly Stack<Dictionary<Type, object>> __componentFieldAccessorCache = [];
  static bool _onDestroyedSubscribed;

  public ZDO ZDO { get; } = zdo;
  internal PrefabInfo? PrefabInfo
  {
    get;
    set
    {
      if (ComponentFieldAccessors is { } componentFieldAccessors)
      {
        foreach (IComponentFieldAccessor componentFieldAccessor in componentFieldAccessors.Values)
          componentFieldAccessor.Return();
        componentFieldAccessors.Clear();
        __componentFieldAccessorCache.Push(componentFieldAccessors);
      }

      field = value;
      Processors = value?.EnabledProcessors ?? [];
      HasProcessors = Processors.Count is not 0;
      ExclusivityCheckDone = false;
      ExclusivelyClaimedBy = default;
      _hasFields = default;
      ComponentFieldAccessors = default;
      ScheduleBefore = float.NaN;
      _destroyed = default;
      Recreated = default;
#if DEBUG
      Debug = default;
#endif
    }
  }

  Action<ServersideQoLZDO>? _destroyed;
  public event Action<ServersideQoLZDO>? Destroyed
  {
    add
    {
      if (!_onDestroyedSubscribed)
      {
        ZDOMan.instance.m_onZDODestroyed += OnDestroyed;
        _onDestroyedSubscribed = true;
      }
      _destroyed += value;
    }
    remove => _destroyed -= value;
  }

  public delegate void RecreatedHandler(ServersideQoLZDO oldZdo, ServersideQoLZDO newZdo);
  public event RecreatedHandler? Recreated;

  public TPrefabInfo? GetProcessorPrefabInfo<TPrefabInfo>()
      where TPrefabInfo : notnull, ProcessorPrefabInfo
      => PrefabInfo?.GetProcessorPrefabInfo<TPrefabInfo>();

  [Conditional("DEBUG")]
  public void AssertHasProcessorPrefabInfo<TPrefabInfo>()
      where TPrefabInfo : notnull, ProcessorPrefabInfo
      => System.Diagnostics.Debug.Assert(GetProcessorPrefabInfo<TPrefabInfo>() is not null);

  internal bool HasProcessors { get; private set; }
  internal IReadOnlyList<Processor> Processors { get; private set; } = [];
  internal bool ExclusivityCheckDone { get; set; }
  internal Processor? ExclusivelyClaimedBy { get; set; }
  bool? _hasFields;
  static readonly int __hasFieldsHash = ZNetView.CustomFieldsStr.GetStableHashCode();
  public bool HasFields => _hasFields ??= ZDO.GetBool(__hasFieldsHash);
  internal Dictionary<Type, object>? ComponentFieldAccessors { get; private set; }
  internal float ScheduleBefore { get; set; } = float.NaN;
  public Timestamp OwnerTimestamp { get; private set; }

#if DEBUG
  public int Debug { get; set; }
#endif

  /// <summary>
  /// Delays rescheduling for max <paramref name="delayInSeconds"/>.
  /// The lowest delay wins if this method is called multiple times.
  /// Changed instances (owner/data revision changes) are always processed immediatly and are not affected by this delay.
  /// </summary>
  public void DelaySchedulingFor(float delayInSeconds)
  {
    var scheduleBefore = Time.realtimeSinceStartup + delayInSeconds;
    if (!(scheduleBefore > ScheduleBefore))
      ScheduleBefore = scheduleBefore;
  }

  public void SetComponentHasFields()
  {
    if (_hasFields is not true)
      ZDO.Set(__hasFieldsHash, (_hasFields = true).Value);
  }

  int _prevPrefab = -1;
  internal bool UpdatePrefab()
  {
    var prefab = ZDO.GetPrefab();
    if (prefab == _prevPrefab)
      return false;
    _prevPrefab = prefab;
    return true;
  }

  ushort _prevOwnerRev = ushort.MaxValue;
  uint _prevDataRev = uint.MaxValue;
  internal (bool OwnerRevChanged, bool DataRevChanged) UpdateOwnerAndDataRevisions()
  {
    var result = (OwnerRevChanged: ZDO.OwnerRevision != _prevOwnerRev, DataRevChanged: ZDO.DataRevision != _prevDataRev);
    if (result.OwnerRevChanged)
      OwnerTimestamp = Timestamp.Now;
    (_prevOwnerRev, _prevDataRev) = (ZDO.OwnerRevision, ZDO.DataRevision);
    return result;
  }

  static void OnDestroyed(ZDO zdo)
  {
    try { zdo.ServersideQoLZDO._destroyed?.Invoke(zdo.ServersideQoLZDO); }
    catch (Exception ex)
    {
      ServersideQoLPlugin.Logger.LogError($"Exception thrown in {nameof(Destroyed)} handler of {zdo.ServersideQoLZDO.PrefabInfo?.PrefabName}: {ex}");
    }
  }

  internal void Unregister(IReadOnlyList<Processor> processors)
  {
    static IReadOnlyList<Processor> UnregisterCore(IReadOnlyList<Processor> processors, IReadOnlyList<Processor> zdoProcessors)
    {
      if (zdoProcessors.Count is 0)
        return zdoProcessors;

      var hash = 0;
      foreach (var processor in zdoProcessors.Enumerate())
      {
        var keep = true;
        foreach (var remove in processors.Enumerate())
        {
          if (processor == remove)
          {
            keep = false;
            break;
          }
        }
        if (keep)
          hash = (hash, processor).GetHashCode();
      }

      if (!__processors.TryGetValue(hash, out var newProcessors))
      {
        var list = new List<Processor>();
        __processors.Add(hash, newProcessors = list);
        foreach (var processor in zdoProcessors.Enumerate())
        {
          var keep = true;
          foreach (var remove in processors.Enumerate())
          {
            if (processor == remove)
            {
              keep = false;
              break;
            }
          }
          if (keep)
            list.Add(processor);
        }
      }
      return newProcessors;
    }

    Processors = UnregisterCore(processors, Processors);
    HasProcessors = Processors.Count is not 0;
  }

  public void UnregisterAllExcept(Processor keep)
  {
    static IReadOnlyList<Processor> UnregisterAllExceptCore(Processor keep, IReadOnlyList<Processor> zdoProcessors)
    {
      var found = false;
      foreach (var processor in zdoProcessors.Enumerate())
      {
        if (processor == keep)
        {
          found = true;
          break;
        }
      }
      if (!found)
        return [];
      var hash = (0, keep).GetHashCode();
      if (!__processors.TryGetValue(hash, out var processors))
        __processors.Add(hash, processors = [keep]);
      return processors;
    }

    Processors = UnregisterAllExceptCore(keep, Processors);
    HasProcessors = Processors.Count is not 0;
  }

  public bool Reregister(Processor processor)
  {
    static IReadOnlyList<Processor> ReregisterCore(Processor reregister, IReadOnlyList<Processor> zdoProcessors, IReadOnlyList<Processor> allProcessors)
    {
      foreach (var toKeep in zdoProcessors.Enumerate())
      {
        if (toKeep == reregister)
          return zdoProcessors;
      }
      
      var hash = 0;
      foreach (var processor in allProcessors.Enumerate())
      {
        var keep = processor == reregister;
        if (!keep)
        {
          foreach (var toKeep in zdoProcessors.Enumerate())
          {
            if (processor == toKeep)
            {
              keep = true;
              break;
            }
          }
        }
        if (keep)
          hash = (hash, processor).GetHashCode();
      }

      if (!__processors.TryGetValue(hash, out var newProcessors))
      {
        var list = new List<Processor>();
        __processors.Add(hash, newProcessors = list);
        foreach (var processor in allProcessors.Enumerate())
        {
          var keep = processor == reregister;
          if (!keep)
          {
            foreach (var toKeep in zdoProcessors.Enumerate())
            {
              if (processor == toKeep)
              {
                keep = true;
                break;
              }
            }
          }
          if (keep)
            list.Add(processor);
        }
      }
      return newProcessors;
    }

    var processors = ReregisterCore(processor, Processors, PrefabInfo?.EnabledProcessors ?? []);
    if (processors == Processors)
      return false;
    Processors = processors;
    HasProcessors = Processors.Count is not 0;
    return true;
  }

  public void UnregisterAll()
  {
    Processors = [];
    HasProcessors = false;
  }

  public void ReregisterAll()
  {
    if (ExclusivityCheckDone && ExclusivelyClaimedBy is not null)
      return;

    Processors = PrefabInfo?.EnabledProcessors ?? [];
    HasProcessors = Processors.Count is not 0;
    ExclusivityCheckDone = false;
  }

  public ComponentFieldAccessor<TComponent> Fields<TComponent>() where TComponent : MonoBehaviour
  {
    if (ComponentFieldAccessors is not { } accessors || !accessors.TryGetValue(typeof(TComponent), out var accessorObj))
    {
      PrefabInfo ??= ServersideQoLPlugin.Instance.GetPrefabInfo(ZDO.GetPrefab());
      accessorObj = ComponentFieldAccessor<TComponent>.Get(this, PrefabInfo.Components[typeof(TComponent)]);

      if (!__componentFieldAccessorCache.TryPop(out accessors))
        accessors = [];
      accessors.Add(typeof(TComponent), accessorObj);
    }
    return (ComponentFieldAccessor<TComponent>)accessorObj;
  }

  public void Destroy()
  {
    ClaimOwnershipInternal();
    ZDOMan.instance.DestroyZDO(ZDO);
  }

  public ServersideQoLZDO CreateClone(bool cloneProcessors, bool cloneEventHandlers)
  {
    var prefab = ZDO.GetPrefab();
    var pos = ZDO.GetPosition();
    var owner = ZDO.GetOwner();
    SingletonCache<ZPackage>.Instance.Clear();
    ZDO.Serialize(SingletonCache<ZPackage>.Instance);
    SingletonCache<ZPackage>.Instance.Flush();

    var zdo = ZDOMan.instance.CreateNewZDO(pos, prefab);
    SingletonCache<ZPackage>.Instance.SetPos(0);
    zdo.Deserialize(SingletonCache<ZPackage>.Instance);
    zdo.SetOwnerInternal(owner);
    var szdo = zdo.ServersideQoLZDO;
    szdo.PrefabInfo = PrefabInfo;
    if (cloneProcessors)
    {
      szdo.Processors = Processors;
      szdo.HasProcessors = HasProcessors;
      szdo.ExclusivityCheckDone = ExclusivityCheckDone;
      szdo.ExclusivelyClaimedBy = ExclusivelyClaimedBy;
    }
    if (cloneEventHandlers)
    {
      szdo._destroyed = _destroyed;
      szdo.Recreated = Recreated;
    }
    return szdo;
  }

  public ZDOSnapshot GetSnapshot()
  {
    SingletonCache<ZPackage>.Instance.Clear();
    ZDO.Serialize(SingletonCache<ZPackage>.Instance);
    return new(ZDO.GetPrefab(), ZDO.GetPosition(), ZDO.GetOwner(), SingletonCache<ZPackage>.Instance.GetArray());
  }

  public ServersideQoLZDO Recreate()
  {
    var zdo = CreateClone(true, true);

    // Call before Destroy and thus before ZDOMan.instance.m_onZDODestroyed
    try { Recreated?.Invoke(this, zdo); }
    catch (Exception ex)
    {
      ServersideQoLPlugin.Logger.LogError($"Exception thrown in {nameof(Recreated)} handler of {PrefabInfo?.PrefabName}: {ex}");
    }

    if (PrefabInfo is { ReleaseOwnershipOnRecreate: true })
      zdo.ReleaseOwnershipInternal(); // required for physics to work again

    Destroy();
    return zdo;
  }

  [Obsolete(null, true)]
  public TimeSpan GetTimeSinceSpawned() => ZNet.instance.GetTime() - Vars.GetSpawnTime();

  public void ClaimOwnership() => ZDO.SetOwner(ZDOMan.GetSessionID());
  public void ClaimOwnershipInternal() => ZDO.SetOwnerInternal(ZDOMan.GetSessionID());
  public void ReleaseOwnership() => ZDO.SetOwner(0);
  public void ReleaseOwnershipInternal() => ZDO.SetOwnerInternal(0);

  public bool IsOwnerOrUnassigned()
  {
    if (!ZDO.HasOwner() || ZDO.IsOwner())
      return true;
    var owner = ZDO.GetOwner();
    if (owner == PlayerID.GetModPlayerID().Value)
      return true;
    
    if (ZNet.instance.GetPeer(owner)?.ServersideQoLPeer is not { } peer || !ZNetScene.InActiveArea(ZDO.GetPosition(), peer.RefPos))
    {
      ReleaseOwnershipInternal();
      return true;
    }

    return false;
  }

  public void SetModAsCreator() => SetModAsCreator(Processor.CreatorMarkers.None);
  public void SetModAsCreator(Processor.CreatorMarkers marker) => Vars.SetCreator(PlayerID.GetModPlayerID((uint)marker));
  public bool IsModCreator(out Processor.CreatorMarkers marker)
  {
    marker = Processor.CreatorMarkers.None;
    var creator = Vars.GetCreator();
    if (!creator.IsModPlayerID(out uint lowerBits))
      return false;
    marker = (Processor.CreatorMarkers)lowerBits;
    return true;
  }
  public bool IsModCreator() => IsModCreator(out _);

  public bool IsAnyCloserThan(IReadOnlyList<Peer> peers, float distance)
  {
    distance *= distance;
    var pos = ZDO.GetPosition();
    foreach (var peer in peers.Enumerate())
    {
      if (Utils.DistanceSqr(peer.RefPos, pos) < distance)
        return true;
    }
    return false;
  }

  public bool Equals(ServersideQoLZDO? other) => ZDO.Equals(other?.ZDO);
  public override bool Equals(object obj) => Equals(obj as ServersideQoLZDO);
  public override int GetHashCode() => ZDO.GetHashCode();

  [Conditional("DEBUG")]
  public void AssertIs<T>()
    where T : MonoBehaviour
    => System.Diagnostics.Debug.Assert(PrefabInfo?.HasComponent<T>() is true);

  [Conditional("DEBUG")]
  public void AssertIsAll<T1, T2>()
    where T1 : MonoBehaviour
    where T2 : MonoBehaviour
    => System.Diagnostics.Debug.Assert(
        PrefabInfo?.HasComponent<T1>() is true &&
        PrefabInfo?.HasComponent<T2>() is true);

  public ServersideQoLZDO AssertAndReturn<T>()
    where T : MonoBehaviour
  {
    AssertIs<T>();
    return this;
  }
}
