using HarmonyLib;
using ServersideQoL.Processors;
using ServersideQoL.Utilities;
using UnityEngine;

namespace ServersideQoL.JustPause;

[Processor(Id)]
[DependsOn<PlayerRegistryProcessor>]
public sealed class PauseProcessor : Processor<PauseProcessor.PrefabInfo>
{
  public const string Id = "7234606a-7b0b-44b9-a21b-369910ef03dd";

  public sealed record PrefabInfo(Player? Player, BaseAI? BaseAI, Projectile? Projectile) : ProcessorPrefabInfo;

  Timestamp? _pauseStart;
  Timestamp _nextMessage;
  bool _paused;
  readonly Dictionary<ServersideQoLZDO, State> _states = [];
  readonly HashSet<ServersideQoLZDO> _creatures = [];
  readonly List<ZDOSnapshot> _creatureSnapshots = [];

  protected override void Initialize()
  {
    _paused = false;
    _states.Clear();
    _creatures.Clear();
    _creatureSnapshots.Clear();
    Instance<PlayerRegistryProcessor>().EmoteDetected -= OnEmoteDetected;
    Instance<PlayerRegistryProcessor>().EmoteDetected += OnEmoteDetected;
  }

  protected override ProcessResult Process(ServersideQoLZDO zdo, IReadOnlyList<Peer> peers, PrefabInfo prefabInfo)
  {
    if (prefabInfo.Player is not null)
    {
      if (_states.Count != PeersEnumerable.Instance.Count || _states.Values.Any(static x => x.PlayerState.Emote is not Emotes.Sit))
      {
        if (_paused) // resume
        {
          _paused = false;

          foreach (var state in _states.Values)
          {
            state.PlayerState.RemoveGlobalKeyModification(GlobalKeys.FoodRate);
            state.PlayerState.RemoveGlobalKeyModification(GlobalKeys.StaminaRegenRate);
            state.PlayerState.RemoveGlobalKeyModification(GlobalKeys.EnemyDamage);

            zdo = state.PlayerState.ZDO;
            //zdo.RPC.Player.UseEitr(zdo.Vars.GetEitr() - state.Eitr);
            zdo.RPC.Character.Damage(new(zdo.Vars.GetHealth() - state.Health));
          }

          foreach (var snapshot in _creatureSnapshots)
            ZDOMan.instance.CreateNewZDO(snapshot);
          _creatureSnapshots.Clear();
        }
      }
      else if (_paused)
      {
        var now = Timestamp.Now;
        if (_nextMessage <= now)
        {
          RPC.ShowMessage(peers, MessageHud.MessageType.Center, Config.Instance.Localization.Value.Paused);
          _nextMessage = now.AddSeconds(2);
        }
      }
      else if (_pauseStart is { } pauseStart)
      {
        var now = Timestamp.Now;
        if (pauseStart <= now)
        {
          _paused = true;
          _nextMessage = default;
          Patches.EnsurePatched();
          foreach (var playerState in Instance<PlayerRegistryProcessor>().PlayerStates)
          {
            playerState.AddOrUpdateGlobalKeyModification(GlobalKeys.FoodRate, 0f);
            playerState.AddOrUpdateGlobalKeyModification(GlobalKeys.StaminaRegenRate, 0f);
            playerState.AddOrUpdateGlobalKeyModification(GlobalKeys.EnemyDamage, 0f);
            if (!_states.TryGetValue(playerState.ZDO, out var state))
            {
              Logger.DevLog("Player state not found");
              continue;
            }
            state.PlayerState = playerState;
            state.Health = Mathf.Max(1, playerState.ZDO.Vars.GetHealth());
            state.Eitr = playerState.ZDO.Vars.GetEitr();
          }

          foreach (var creature in _creatures)
          {
            _creatureSnapshots.Add(creature.GetSnapshot());
            creature.Destroyed -= OnCreatureDestroyed;
            creature.Destroy();
          }
          _creatures.Clear();
        }
        else
        {
          var delay = pauseStart.Seconds - now.Seconds;
          if (_nextMessage <= now)
          {
            RPC.ShowMessage(peers, MessageHud.MessageType.Center, Config.Instance.Localization.Value.FormatPauseIn(delay));
            _nextMessage = now.AddSeconds(Mathf.Min(1, delay));
          }
        }
      }
    }
    else if (prefabInfo.BaseAI is not null)
    {
      if (_paused)
        return ProcessResult.DestroyZDO;

      if (_creatures.Add(zdo))
      {
        zdo.Destroyed -= OnCreatureDestroyed;
        zdo.Destroyed += OnCreatureDestroyed;
      }
    }
    else if (prefabInfo.Projectile is not null)
    {
      if (_paused)
        return ProcessResult.DestroyZDO;
    }

    return default;
  }

  void OnPlayerDestroyed(ServersideQoLZDO zdo) => _states.Remove(zdo);
  void OnCreatureDestroyed(ServersideQoLZDO zdo) => _creatures.Remove(zdo);

  void OnEmoteDetected(PlayerState playerState, Emotes emote)
  {
    if (emote is not Emotes.Sit)
    {
      playerState.ZDO.Destroyed -= OnPlayerDestroyed;
      _states.Remove(playerState.ZDO);
    }
    else
    {
      if (!_states.TryGetValue(playerState.ZDO, out var state))
      {
        _states.Add(playerState.ZDO, state = new(playerState));
        playerState.ZDO.Destroyed -= OnPlayerDestroyed;
        playerState.ZDO.Destroyed += OnPlayerDestroyed;
      }
      state.PlayerState = playerState;
    }

    if (!_paused)
      _pauseStart = Timestamp.Now.AddSeconds(Config.Instance.PauseDelay.Value);
  }

  sealed class State(PlayerState playerState)
  {
    public PlayerState PlayerState { get; set; } = playerState;
    public float Health { get; set; }
    public float Eitr { get; set; }
  }

  static class Patches
  {
    static bool _patched;

    public static void EnsurePatched()
    {
      if (_patched)
        return;
      JustPausePlugin.HarmonyInstance.PatchAll(typeof(Patches));
      _patched = true;
    }

    [HarmonyPrefix, HarmonyPatch(typeof(ZNet), "UpdateNetTime")]
    static bool UpdateNetTimePrefix() => !Instance<PauseProcessor>()._paused;

    [HarmonyPrefix, HarmonyPatch(typeof(RandEventSystem), "UpdateRandomEvent")]
    static bool UpdateRandEventPrefix() => !Instance<PauseProcessor>()._paused;
  }
}
