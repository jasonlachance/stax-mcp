using StaxMcp.Core.Models;

namespace StaxMcp.Tests.Unit;

/// <summary>
/// Centralized test data builder for creating sample domain objects
/// </summary>
public static class TestDataBuilder
{
    /// <summary>
    /// Creates a sample transaction with default or custom values
    /// </summary>
    public static Transaction CreateSampleTransaction(
        string id = "txn_001",
        int total = 5000,
        string status = "approved",
        string? customerId = null,
        string paymentMethodType = "credit_card")
    {
        return new Transaction
        {
            Id = id,
            Total = total,
            Status = status,
            Created = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ"),
            Customer = new CustomerInfo
            {
                Id = customerId ?? "cus_123",
                FirstName = "John",
                LastName = "Doe",
                Email = "john.doe@example.com"
            },
            PaymentMethod = new TransactionPaymentMethod
            {
                Type = paymentMethodType,
                LastFour = "4242"
            }
        };
    }

    /// <summary>
    /// Creates a list of sample transactions with incremental IDs and varying properties
    /// </summary>
    public static List<Transaction> CreateSampleTransactions(int count, int startIndex = 0)
    {
        var transactions = new List<Transaction>();
        for (int i = 0; i < count; i++)
        {
            var index = startIndex + i + 1;
            transactions.Add(new Transaction
            {
                Id = $"txn_{index:D3}",
                Total = index * 100,
                Status = index % 2 == 0 ? "approved" : "declined",
                Created = DateTime.UtcNow.AddDays(-i).ToString("yyyy-MM-ddTHH:mm:ssZ"),
                Customer = new CustomerInfo
                {
                    Id = $"cus_{(index % 5) + 1:D3}",
                    FirstName = $"Customer{(index % 5) + 1}",
                    LastName = "Test",
                    Email = $"customer{(index % 5) + 1}@example.com"
                },
                PaymentMethod = new TransactionPaymentMethod
                {
                    Type = index % 3 == 0 ? "credit_card" : (index % 3 == 1 ? "bank_account" : "digital_wallet")
                }
            });
        }
        return transactions;
    }

    /// <summary>
    /// Creates a sample payment method with default or custom values
    /// </summary>
    public static PaymentMethod CreateSamplePaymentMethod(
        string id = "pm_001",
        string method = "credit_card",
        string? customerId = null,
        string lastFour = "4242",
        bool isDefault = true)
    {
        return new PaymentMethod
        {
            Id = id,
            Method = method,
            PersonName = "John Doe",
            CardType = "visa",
            LastFour = lastFour,
            CardExpMonth = "12",
            CardExpYear = "2025",
            IsDefault = isDefault,
            CustomerId = customerId ?? "cus_123"
        };
    }

    /// <summary>
    /// Creates a sample invoice with default or custom values
    /// </summary>
    public static Invoice CreateSampleInvoice(
        string id = "inv_001",
        string? customerId = null,
        int total = 10000,
        string status = "paid")
    {
        return new Invoice
        {
            Id = id,
            CustomerId = customerId ?? "cus_123",
            Total = total,
            Status = status,
            Created = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ"),
            DueDate = DateTime.UtcNow.AddDays(30).ToString("yyyy-MM-ddTHH:mm:ssZ")
        };
    }
}
