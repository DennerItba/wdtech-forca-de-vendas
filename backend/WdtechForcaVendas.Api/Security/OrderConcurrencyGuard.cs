using System.Collections.Concurrent;

namespace WdtechForcaVendas.Api.Security;

/// <summary>
/// Serializa operações concorrentes por OperationUuid para impedir duplicidade e condições de corrida
/// durante envios e sincronizações simultâneas.
/// </summary>
public sealed class OrderConcurrencyGuard
{
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _locks = new(StringComparer.OrdinalIgnoreCase);

    public async Task<IDisposable> AcquireAsync(string operationUuid, CancellationToken ct)
    {
        var key = operationUuid.Trim();
        var sem = _locks.GetOrAdd(key, _ => new SemaphoreSlim(1, 1));
        await sem.WaitAsync(ct);
        return new Releaser(sem);
    }

    private sealed class Releaser(SemaphoreSlim sem) : IDisposable
    {
        public void Dispose() => sem.Release();
    }
}
