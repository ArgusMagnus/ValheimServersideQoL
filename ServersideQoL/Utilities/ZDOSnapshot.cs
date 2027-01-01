using UnityEngine;

namespace ServersideQoL.Utilities;

public sealed record ZDOSnapshot(int Prefab, Vector3 Position, long Owner, byte[] Data);
