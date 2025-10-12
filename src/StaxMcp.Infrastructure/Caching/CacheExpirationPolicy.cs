namespace StaxMcp.Infrastructure.Caching;

/// <summary>
/// Cache expiration policies for different data types.
/// </summary>
public static class CacheExpirationPolicy
{
    /// <summary>
    /// Transaction details: 10 minutes
    /// </summary>
    public static readonly TimeSpan TransactionDetails = TimeSpan.FromMinutes(10);

    /// <summary>
    /// Transaction lists: 5 minutes
    /// </summary>
    public static readonly TimeSpan TransactionLists = TimeSpan.FromMinutes(5);

    /// <summary>
    /// Payment methods: 15 minutes
    /// </summary>
    public static readonly TimeSpan PaymentMethods = TimeSpan.FromMinutes(15);

    /// <summary>
    /// Invoice details: 10 minutes
    /// </summary>
    public static readonly TimeSpan InvoiceDetails = TimeSpan.FromMinutes(10);

    /// <summary>
    /// Invoice lists: 2 minutes
    /// </summary>
    public static readonly TimeSpan InvoiceLists = TimeSpan.FromMinutes(2);
}
