using Billing.Application.Receipts;
using Billing.Domain;
using Microsoft.Extensions.DependencyInjection;

namespace Billing.Integration.Tests.Support;

internal sealed class StubReceiptReader(Exception? failure = null) : IReceiptReader
{
    public static Action<IServiceCollection> Register(Exception? failure = null) =>
        services => services.AddSingleton<IReceiptReader>(new StubReceiptReader(failure));

    public Task<IReadOnlyList<PurchaseReceipt>> ListAsync(
        AccountId accountId,
        ReceiptCursor? after,
        int count,
        CancellationToken cancellationToken
    ) =>
        failure is null
            ? Task.FromResult<IReadOnlyList<PurchaseReceipt>>([])
            : Task.FromException<IReadOnlyList<PurchaseReceipt>>(failure);

    public Task<PurchaseReceipt?> FindAsync(AccountId accountId, OrderId id, CancellationToken cancellationToken) =>
        failure is null
            ? Task.FromResult<PurchaseReceipt?>(null)
            : Task.FromException<PurchaseReceipt?>(failure);
}
