using UnityEngine;

namespace DishNet
{
    /// <summary>Log lines are prefixed with <c>[DishNet]</c>.</summary>
    internal static class Log
    {
        private const string Prefix = "[DishNet] ";

        internal static void Info(string message) => Debug.Log(Prefix + message);
        internal static void Warn(string message) => Debug.LogWarning(Prefix + message);
        internal static void Error(string message) => Debug.LogError(Prefix + message);
    }
}
