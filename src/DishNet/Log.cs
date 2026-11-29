using UnityEngine;

namespace DishNet
{
    /// <summary>
    /// Log lines are prefixed with <c>[DishNet]</c>. <see cref="Info"/>, <see cref="Warn"/> and
    /// <see cref="Error"/> always log: what was loaded, things that look wrong, and rare events.
    /// <see cref="Detail"/> logs only with <c>debug = true</c> in DishNet.cfg: lines that repeat
    /// every scene or follow what the network does.
    /// </summary>
    internal static class Log
    {
        private const string Prefix = "[DishNet] ";

        internal static void Info(string message) => Debug.Log(Prefix + message);
        internal static void Detail(string message) { if (Config.DebugLog) Debug.Log(Prefix + message); }
        internal static void Warn(string message) => Debug.LogWarning(Prefix + message);
        internal static void Error(string message) => Debug.LogError(Prefix + message);
    }
}
