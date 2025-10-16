using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging;
using Moq;
using StaxMcp.Core.Models;
using StaxMcp.Infrastructure.Clients;
using StaxMcp.Tools.Invoices;

namespace StaxMcp.Tests.Unit.Tools;

public sealed class GetInvoiceSummaryToolTests
{
    private readonly Mock<IStaxApiClient> _mockApiClient;
    private readonly Mock<IDistributedCache> _mockCache;
    private readonly Mock<ILogger<GetInvoiceSummaryTool>> _mockLogger;
    private readonly GetInvoiceSummaryTool _tool;

    public GetInvoiceSummaryToolTests()
    {
        _mockApiClient = new Mock<IStaxApiClient>();
        _mockCache = new Mock<IDistributedCache>();
        _mockLogger = new Mock<ILogger<GetInvoiceSummaryTool>>();
        _tool = new GetInvoiceSummaryTool(_mockApiClient.Object, _mockCache.Object, _mockLogger.Object);
    }

    [Fact]
    public async Task GetInvoiceSummaryAsync_WithValidParameters_ReturnsInvoiceSummary()
    {
        // Arrange
        var startDate = "2023-01-01";
        var endDate = "2023-12-31";
        var limit = 100;
        var offset = 0;

        var mockInvoices = CreateMockInvoiceData();
        dynamic apiResponse = new System.Dynamic.ExpandoObject();
        apiResponse.data = mockInvoices;

        _mockApiClient.Setup(x => x.GetAsync<dynamic>(
            "/invoices",
            It.IsAny<IDictionary<string, string>>(),
            It.IsAny<CancellationToken>()))
            .ReturnsAsync((object)apiResponse);

        _mockCache.Setup(x => x.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((byte[])null!);

        // Act
        var result = await _tool.GetInvoiceSummaryAsync(startDate, endDate, limit, offset);

        // Assert
        Assert.NotNull(result);
        Assert.NotNull(result.Summary);
        Assert.Equal(3, result.Summary.TotalInvoices);
        Assert.Equal(300000, result.Summary.TotalAmount);
        Assert.Equal(startDate, result.Summary.PeriodStart);
        Assert.Equal(endDate, result.Summary.PeriodEnd);
    }

    [Theory]
    [InlineData("invalid-date", "2023-12-31")]
    [InlineData("2023-01-01", "invalid-date")]
    [InlineData("2023-12-31", "2023-01-01")] // End before start
    public async Task GetInvoiceSummaryAsync_WithInvalidDates_ThrowsArgumentException(string startDate, string endDate)
    {
        // Act & Assert
        await Assert.ThrowsAsync<ArgumentException>(() => _tool.GetInvoiceSummaryAsync(startDate, endDate));
    }

    [Theory]
    [InlineData(null, "2023-12-31")]
    [InlineData("", "2023-12-31")]
    [InlineData("2023-01-01", null)]
    [InlineData("2023-01-01", "")]
    public async Task GetInvoiceSummaryAsync_WithNullOrEmptyDates_ThrowsArgumentNullException(string startDate, string endDate)
    {
        // Act & Assert
        await Assert.ThrowsAsync<ArgumentNullException>(() => _tool.GetInvoiceSummaryAsync(startDate, endDate));
    }

    private static IEnumerable<dynamic> CreateMockInvoiceData()
    {
        var invoices = new List<dynamic>();

        // Create first invoice
        dynamic invoice1 = new System.Dynamic.ExpandoObject();
        invoice1.id = "inv_001";
        invoice1.customer_id = "cust_001";
        invoice1.customer_name = "John Doe";
        invoice1.customer_email = "john@example.com";
        invoice1.customer_company = "Doe Corp";
        invoice1.amount_due = 100000L; // $1000.00
        invoice1.status = "paid";
        invoice1.created_date = "2023-01-15";
        invoice1.due_date = "2023-02-14";
        invoice1.paid_date = "2023-02-10";
        invoices.Add(invoice1);

        // Create second invoice
        dynamic invoice2 = new System.Dynamic.ExpandoObject();
        invoice2.id = "inv_002";
        invoice2.customer_id = "cust_002";
        invoice2.customer_name = "Jane Smith";
        invoice2.customer_email = "jane@example.com";
        invoice2.customer_company = "Smith LLC";
        invoice2.amount_due = 150000L; // $1500.00
        invoice2.status = "sent";
        invoice2.created_date = "2023-02-01";
        invoice2.due_date = "2023-03-03";
        invoice2.paid_date = null;
        invoices.Add(invoice2);

        // Create third invoice
        dynamic invoice3 = new System.Dynamic.ExpandoObject();
        invoice3.id = "inv_003";
        invoice3.customer_id = "cust_001";
        invoice3.customer_name = "John Doe";
        invoice3.customer_email = "john@example.com";
        invoice3.customer_company = "Doe Corp";
        invoice3.amount_due = 50000L; // $500.00
        invoice3.status = "paid";
        invoice3.created_date = "2023-03-01";
        invoice3.due_date = "2023-03-31";
        invoice3.paid_date = "2023-03-25";
        invoices.Add(invoice3);

        return invoices;
    }
}
