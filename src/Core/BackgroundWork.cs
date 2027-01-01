using System;
using System.Threading;

namespace Glint
{
    // Keep the UI process alive if the last window closes during an operation.
    sealed class BackgroundWork : IDisposable
    {
        static int pending;
        internal static bool Busy => Volatile.Read(ref pending) != 0;

        internal BackgroundWork() => Interlocked.Increment(ref pending);
        public void Dispose() => Interlocked.Decrement(ref pending);
    }
}
