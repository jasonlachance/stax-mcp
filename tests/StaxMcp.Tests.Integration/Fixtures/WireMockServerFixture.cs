using WireMock.Server;
using WireMock.Settings;

namespace StaxMcp.Tests.Integration.Fixtures;

/// <summary>
/// Shared WireMock server fixture for integration tests.
/// Implements IDisposable to ensure proper cleanup after tests.
/// </summary>
public class WireMockServerFixture : IDisposable
{
    public WireMockServer Server { get; }
    public string BaseUrl => Server.Url!;

    public WireMockServerFixture()
    {
        Server = WireMockServer.Start(new WireMockServerSettings
        {
            Port = 0, // Random available port
            UseSSL = false
        });
    }

    public void Dispose()
    {
        Server?.Stop();
        Server?.Dispose();
        GC.SuppressFinalize(this);
    }
}
