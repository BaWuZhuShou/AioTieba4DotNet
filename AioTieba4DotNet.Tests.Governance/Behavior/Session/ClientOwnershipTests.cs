#nullable enable
using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using AioTieba4DotNet.Contracts;
using AioTieba4DotNet.Session;
using AioTieba4DotNet.Tests.Governance.Support;
using AioTieba4DotNet.Tests.Platform.Contracts;
using AioTieba4DotNet.Transport.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Account = AioTieba4DotNet.Contracts.Account;

namespace AioTieba4DotNet.Tests.Governance.Behavior.Session;

[TestClass]
[TestCategory(OnlineTestContractCategories.Architecture)]
public sealed class ClientOwnershipTests
{
    private static readonly Uri FixtureUri = new("https://fixture.invalid/session");

    [TestMethod]
    public void DirectConstructionPreservesGuestAndAuthenticatedInputs()
    {
        using var guest = new TiebaClient();
        var guestSession = GetSession(guest);
        Assert.IsFalse(guestSession.IsAuthenticated);
        Assert.IsNull(guestSession.HttpCore.Account);

        var bduss = new string('b', 192);
        var stoken = new string('s', 64);
        using var authenticated = new TiebaClient(bduss, stoken);
        AssertCredentials(authenticated, bduss, stoken);

        var account = new Account(new string('a', 192), new string('t', 64));
        using var fromAccount = new TiebaClient(account);
        AssertCredentials(fromAccount, account.Bduss, account.Stoken);

        var options = new TiebaOptions { MaxReadRetryAttempts = 3, RequestTimeout = TimeSpan.FromSeconds(42) };
        using var fromOptions = new TiebaClient(options);
        var runtime = GetSession(fromOptions).Options;
        Assert.AreSame(options, runtime);
        Assert.AreEqual(3, runtime.MaxReadRetryAttempts);
        Assert.AreEqual(TimeSpan.FromSeconds(42), runtime.RequestTimeout);
    }

    [TestMethod]
    public void DirectClientDisposesOwnedHttpClient()
    {
        using var client = new TiebaClient(new TiebaOptions());
        var http = GetSession(client).HttpCore.HttpClient;

        client.Dispose();

        Assert.ThrowsExactly<ObjectDisposedException>(http.CancelPendingRequests);
    }

    [TestMethod]
    public async Task BorrowedClientSurvivesCoreDisposal()
    {
        var borrowedHandler = new ControlledHttpHandler((_, _) =>
            Task.FromResult(new HttpResponseMessage { Content = new StringContent("still available") }));
        using var borrowed = new HttpClient(borrowedHandler);
        using (var core = new HttpCore(borrowed)) { core.Dispose(); }

        Assert.AreEqual(0, borrowedHandler.DisposeCount);
        Assert.AreEqual("still available", await borrowed.GetStringAsync(FixtureUri));
        Assert.AreEqual(1, borrowedHandler.SendCount);
    }

    [TestMethod]
    public void OwnedClientIsDisposedExactlyOnce()
    {
        var ownedHandler = new ControlledHttpHandler((_, _) => throw new AssertFailedException());
        using var owned = new HttpClient(ownedHandler);
        using (var core = new HttpCore(new TiebaOptions(), owned, ownsHttpClient: true)) { core.Dispose(); }

        Assert.AreEqual(1, ownedHandler.DisposeCount);
        Assert.ThrowsExactly<ObjectDisposedException>(owned.CancelPendingRequests);
    }

    [TestMethod]
    public void ScopedClientsShareOnlyWithinOneScope()
    {
        using var provider = new ServiceCollection().AddAioTiebaClient(options => options.Bduss = new string('b', 192))
            .BuildServiceProvider();
        using var firstScope = provider.CreateScope();
        using var secondScope = provider.CreateScope();
        var first = firstScope.ServiceProvider.GetRequiredService<ITiebaClient>();
        var second = secondScope.ServiceProvider.GetRequiredService<ITiebaClient>();

        Assert.AreSame(first, firstScope.ServiceProvider.GetRequiredService<ITiebaClient>());
        Assert.AreNotSame(first, second);
        GetSession(first).UpdateTbs("first-scope");
        Assert.IsNull(GetSession(second).CurrentState.Tbs);
        Assert.IsNull(GetSession(second).HttpCore.Account!.Tbs);
    }

    [TestMethod]
    public void InvalidOptionsFailDuringScopedResolution()
    {
        using var provider = new ServiceCollection()
            .AddAioTiebaClient(options => options.Stoken = "stoken-without-bduss").BuildServiceProvider();
        using var scope = provider.CreateScope();
        var error = Assert.ThrowsExactly<TiebaConfigurationException>(
            () => scope.ServiceProvider.GetRequiredService<ITiebaClient>());
        Assert.AreEqual("Stoken cannot be supplied without Bduss.", error.Message);
    }

    [TestMethod]
    public void SingletonFactoryCreatesIndependentClientsWithNamedHttpOptions()
    {
        var services = new ServiceCollection().AddAioTiebaClient();
        services.AddHttpClient("TiebaClient", http => http.BaseAddress = FixtureUri);
        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        var factory = provider.GetRequiredService<ITiebaClientFactory>();
        Assert.AreSame(factory, scope.ServiceProvider.GetRequiredService<ITiebaClientFactory>());
        Assert.IsInstanceOfType<TiebaClientFactory>(factory);
        var options = new TiebaOptions { Bduss = new string('b', 192) };
        using var first = factory.CreateClient(options);
        using var second = factory.CreateClient(options);
        Assert.AreNotSame(first, second);
        var firstSession = GetSession(first);
        var secondSession = GetSession(second);
        Assert.AreEqual(FixtureUri, firstSession.HttpCore.HttpClient.BaseAddress);
        Assert.AreEqual(Timeout.InfiniteTimeSpan, firstSession.HttpCore.HttpClient.Timeout);
        Assert.AreNotSame(firstSession.HttpCore.HttpClient, secondSession.HttpCore.HttpClient);

        firstSession.UpdateZId("first");
        Assert.IsNull(secondSession.CurrentState.ZId);
        Assert.IsNull(secondSession.HttpCore.Account!.ZId);
        secondSession.UpdateZId("second");
        Assert.AreEqual("first", firstSession.CurrentState.ZId);
        Assert.AreEqual("first", firstSession.HttpCore.Account!.ZId);
    }

    [TestMethod]
    public void ConcreteAndRegisteredFactoriesPreserveOverloadInputs()
    {
        using var provider = new ServiceCollection().AddAioTiebaClient().BuildServiceProvider();
        var concrete = new TiebaClientFactory(provider.GetRequiredService<IHttpClientFactory>());
        var registered = provider.GetRequiredService<ITiebaClientFactory>();
        var error = Assert.ThrowsExactly<TiebaConfigurationException>(() => concrete.CreateClient(" \t"));
        Assert.AreEqual("The bduss overload requires a non-empty BDUSS value.", error.Message);

        var firstOptions = new TiebaOptions { MaxReadRetryAttempts = 4, RequestTimeout = TimeSpan.FromSeconds(24) };
        var secondOptions = new TiebaOptions { MaxReadRetryAttempts = 5, RequestTimeout = TimeSpan.FromSeconds(25) };
        using var first = concrete.CreateClient(firstOptions);
        using var second = registered.CreateClient(secondOptions);
        Assert.AreSame(firstOptions, GetSession(first).Options);
        Assert.AreSame(secondOptions, GetSession(second).Options);

        var firstCredentials = new Account(new string('c', 192), new string('u', 64));
        var secondCredentials = new Account(new string('d', 192), new string('v', 64));
        using var firstByValue = concrete.CreateClient(firstCredentials.Bduss, firstCredentials.Stoken);
        using var secondByValue = registered.CreateClient(secondCredentials.Bduss, secondCredentials.Stoken);
        AssertCredentials(firstByValue, firstCredentials.Bduss, firstCredentials.Stoken);
        AssertCredentials(secondByValue, secondCredentials.Bduss, secondCredentials.Stoken);

        var firstAccount = new Account(new string('e', 192), new string('w', 64));
        var secondAccount = new Account(new string('f', 192), new string('x', 64));
        using var firstByAccount = concrete.CreateClient(firstAccount);
        using var secondByAccount = registered.CreateClient(secondAccount);
        AssertCredentials(firstByAccount, firstAccount.Bduss, firstAccount.Stoken);
        AssertCredentials(secondByAccount, secondAccount.Bduss, secondAccount.Stoken);
    }

    [TestMethod]
    public void SameNamedHandlerPoolSharesSyntheticCookieAcrossScopes()
    {
        using var provider = new ServiceCollection().AddAioTiebaClient().BuildServiceProvider();
        using var firstScope = provider.CreateScope();
        using var secondScope = provider.CreateScope();
        var first = GetNamedHandler(firstScope.ServiceProvider);
        Assert.IsTrue(first.UseCookies);
        Assert.AreEqual(DecompressionMethods.GZip, first.AutomaticDecompression);
        first.CookieContainer.Add(FixtureUri, new Cookie("fixture", "first-scope"));

        var second = GetNamedHandler(secondScope.ServiceProvider);
        Assert.AreSame(first.CookieContainer, second.CookieContainer);
        Assert.AreEqual("fixture=first-scope", second.CookieContainer.GetCookieHeader(FixtureUri));
    }

    [TestMethod]
    [DoNotParallelize]
    public async Task NamedHttpLogsOmitSyntheticInputsAndRestoreGlobalFactory()
    {
        var previous = TiebaLogging.Factory;
        // EnableFileLog 会释放原工厂，只有默认的空工厂可以通过 Reset 原样恢复。
        Assert.AreSame(NullLoggerFactory.Instance, previous);
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        var bduss = new string('b', 192);
        const string cookie = "fixture-cookie";
        const string body = "fixture-body";
        const string query = "q=fixture-query&limit=42";
        try
        {
            using var handler = new ControlledHttpHandler(async (request, token) =>
            {
                Assert.AreEqual(bduss, TiebaHttpRequestMetadata.TryGetAccount(request)!.Bduss);
                Assert.AreEqual($"fixture={cookie}; BDUSS={bduss}", request.Headers.GetValues("Cookie").Single());
                Assert.AreEqual(body, await request.Content!.ReadAsStringAsync(token));
                Assert.AreEqual("?" + query, request.RequestUri!.Query);
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("ok") };
            });
            var services = new ServiceCollection().AddAioTiebaClient();
            services.AddSingleton(TiebaLogging.EnableFileLog(path, LogLevel.Trace));
            services.AddHttpClient("TiebaClient", http => http.BaseAddress = FixtureUri)
                .ConfigurePrimaryHttpMessageHandler(() => handler);
            using var provider = services.BuildServiceProvider();
            using var client = provider.GetRequiredService<ITiebaClientFactory>().CreateClient(bduss);
            var core = GetSession(client).HttpCore;
            var response = await core.SendAsync(() => new HttpRequestMessage(HttpMethod.Post, new Uri("?" + query, UriKind.Relative))
            {
                Headers = { { "Cookie", $"fixture={cookie}; BDUSS={bduss}" } },
                Content = new StringContent(body)
            });

            Assert.AreEqual("ok", response);
            Assert.AreEqual(1, handler.SendCount);
            var logs = await File.ReadAllTextAsync(path);
            Assert.Contains("System.Net.Http.HttpClient.TiebaClient", logs);
            Assert.Contains(FixtureUri.AbsolutePath, logs);
            Assert.DoesNotContain(bduss, logs);
            Assert.DoesNotContain(cookie, logs);
            Assert.DoesNotContain(body, logs);
            Assert.DoesNotContain(query, logs);
            Assert.DoesNotContain("fixture-query", logs);
        }
        finally
        {
            TiebaLogging.Reset();
            File.Delete(path);
        }

        Assert.AreSame(previous, TiebaLogging.Factory);
        Assert.IsFalse(TiebaLogging.GetLogger<ClientOwnershipTests>().IsEnabled(LogLevel.Trace));
    }

    private static HttpClientHandler GetNamedHandler(IServiceProvider provider)
    {
        var handler = provider.GetRequiredService<IHttpMessageHandlerFactory>().CreateHandler("TiebaClient");
        while (handler is DelegatingHandler { InnerHandler: { } inner })
            handler = inner;
        return Assert.IsInstanceOfType<HttpClientHandler>(handler);
    }

    private static void AssertCredentials(ITiebaClient client, string bduss, string stoken)
    {
        var session = GetSession(client);
        Assert.IsTrue(session.IsAuthenticated);
        Assert.AreEqual(bduss, session.Options.Bduss);
        Assert.AreEqual(stoken, session.Options.Stoken);
        var account = session.RequireAuthenticatedAccount("fixture");
        Assert.AreEqual(bduss, account.Bduss);
        Assert.AreEqual(stoken, account.Stoken);
    }

    private static TiebaClientSession GetSession(ITiebaClient client)
    {
        Assert.IsNotNull(client.Forums);
        Assert.IsNotNull(client.Threads);
        Assert.IsNotNull(client.Users);
        Assert.IsNotNull(client.Admins);
        Assert.IsNotNull(client.Messages);
        Assert.IsNotNull(client.Client);
        var field = typeof(TiebaClient).GetField("_lifetime", BindingFlags.NonPublic | BindingFlags.Instance);
        return Assert.IsInstanceOfType<TiebaClientSession>(field?.GetValue(client));
    }
}
