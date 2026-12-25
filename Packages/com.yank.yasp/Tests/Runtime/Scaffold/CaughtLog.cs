using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace YanK.Yasp.Tests
{
    // Keeps warnings and exceptions out of the log, where those of ours count as problems, also expected ones.
    public sealed class CaughtLog : ILogHandler, IDisposable
    {
        public readonly List<string> Messages = new List<string>();
        private readonly ILogHandler _before = Debug.unityLogger.logHandler;

        public CaughtLog() => Debug.unityLogger.logHandler = this;

        public void Dispose() => Debug.unityLogger.logHandler = _before;

        public void LogFormat(LogType type, Object context, string format, params object[] values)
        {
            if (type == LogType.Warning) Messages.Add(string.Format(format, values));
            else _before.LogFormat(type, context, format, values);
        }

        public void LogException(Exception exception, Object context) => Messages.Add(exception.Message);
    }
}
