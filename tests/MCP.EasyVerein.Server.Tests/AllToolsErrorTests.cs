using System.Net;
using System.Reflection;
using MCP.EasyVerein.Application.Configuration;
using MCP.EasyVerein.Domain.Interfaces;
using MCP.EasyVerein.Server.Tools;
using ModelContextProtocol.Server;

namespace MCP.EasyVerein.Server.Tests;

/// <summary>
/// Tests for US-0076 over all MCP tools via reflection: every tool reports client failures in the
/// common error format (AK-8, AK-11, AK-16), passes on cancellation (AK-15), and every <c>delete_*</c>
/// tool verifies the delete (AK-1 to AK-7).
/// </summary>
public class AllToolsErrorTests
{
    /// <summary>The number of MCP tools the server had when US-0076 was built (guards the reflection lookup).</summary>
    private const int MinimumToolCount = 112;

    /// <summary>The number of <c>delete_*</c> tools the server had when US-0076 was built.</summary>
    private const int MinimumDeleteToolCount = 22;

    /// <summary>The resources whose GET returns wastebasket entries with a deletion marker (AK-7).</summary>
    private static readonly string[] WastebasketDeleteTools =
    [
        "delete_booking", "delete_invoice", "delete_lending", "delete_inventory_object", "delete_inventory_object_group"
    ];

    /// <summary>Gets every MCP tool method of the server assembly with its tool name.</summary>
    /// <returns>Tool name, declaring type and method for each tool.</returns>
    private static IEnumerable<(string Name, Type Type, MethodInfo Method)> AllTools() =>
        typeof(InvoiceTools).Assembly.GetTypes()
            .Where(t => t.GetCustomAttribute<McpServerToolTypeAttribute>() is not null)
            .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Instance).Select(m => (t, m)))
            .Select(x => (x.t, x.m, Attr: x.m.GetCustomAttribute<McpServerToolAttribute>()))
            .Where(x => x.Attr is not null)
            .Select(x => (ToolName(x.m, x.Attr!), x.t, x.m));

    /// <summary>Returns the MCP tool name (explicit name or the method name in snake_case).</summary>
    /// <param name="method">The tool method.</param>
    /// <param name="attr">The tool attribute.</param>
    /// <returns>The tool name.</returns>
    private static string ToolName(MethodInfo method, McpServerToolAttribute attr) =>
        attr.Name ?? string.Concat(method.Name.Select((ch, i) =>
            i > 0 && char.IsUpper(ch) ? "_" + char.ToLowerInvariant(ch) : char.ToLowerInvariant(ch).ToString()));

    /// <summary>Lists all tool names as theory data.</summary>
    /// <returns>One row per tool.</returns>
    public static IEnumerable<object[]> ToolNames() => AllTools().Select(t => new object[] { t.Name });

    /// <summary>Lists all delete tool names as theory data.</summary>
    /// <returns>One row per delete tool.</returns>
    public static IEnumerable<object[]> DeleteToolNames() =>
        AllTools().Where(t => t.Name.StartsWith("delete_", StringComparison.Ordinal)).Select(t => new object[] { t.Name });

    /// <summary>Lists the delete tools whose resource has a deletion marker as theory data.</summary>
    /// <returns>One row per wastebasket resource.</returns>
    public static IEnumerable<object[]> WastebasketToolNames() => WastebasketDeleteTools.Select(n => new object[] { n });

    /// <summary>Creates a configuration with API URL <c>https://easyverein.com/api</c> and version <c>v2.0</c>.</summary>
    /// <returns>The configuration.</returns>
    private static EasyVereinConfiguration CreateConfig() => new()
    {
        ApiKey = "test",
        ApiUrl = "https://easyverein.com/api",
        ApiVersion = "v2.0"
    };

    /// <summary>Invokes a tool with default arguments against the given client.</summary>
    /// <param name="toolName">The MCP tool name.</param>
    /// <param name="client">The API client.</param>
    /// <param name="ct">The cancellation token passed to the tool.</param>
    /// <returns>The tool response.</returns>
    private static Task<string> InvokeAsync(string toolName, IEasyVereinApiClient client, CancellationToken ct)
    {
        var (_, type, method) = AllTools().Single(t => t.Name == toolName);
        var ctor = type.GetConstructors().Single();
        var instance = ctor.Invoke(ctor.GetParameters()
            .Select(p => p.ParameterType == typeof(IEasyVereinApiClient) ? client : (object)CreateConfig())
            .ToArray());
        var args = method.GetParameters().Select(p =>
            p.ParameterType == typeof(CancellationToken) ? ct
            : p.ParameterType == typeof(long) ? 42L
            : p.HasDefaultValue ? p.DefaultValue
            : p.ParameterType == typeof(int) ? 42
            : p.ParameterType == typeof(string) ? $"value-{p.Name}"
            : p.ParameterType.IsValueType ? Activator.CreateInstance(p.ParameterType)
            : null).ToArray();
        return (Task<string>)method.Invoke(instance, args)!;
    }

    /// <summary>Gets the entity type that the <c>Get…Async</c> method of a delete tool's resource returns.</summary>
    /// <param name="deleteTool">The delete tool name.</param>
    /// <returns>The interface method used to re-read the resource.</returns>
    private static MethodInfo ReadMethodOf(string deleteTool)
    {
        var method = AllTools().Single(t => t.Name == deleteTool).Method;
        var resource = method.Name["Delete".Length..];
        return typeof(IEasyVereinApiClient).GetMethod($"Get{resource}Async")
               ?? throw new InvalidOperationException($"No Get{resource}Async for {deleteTool}");
    }

    /// <summary>Guards the reflection lookup against silently testing fewer tools.</summary>
    [Fact]
    public void Tools_AreFound()
    {
        Assert.True(AllTools().Count() >= MinimumToolCount, $"Found only {AllTools().Count()} tools");
        Assert.True(DeleteToolNames().Count() >= MinimumDeleteToolCount, $"Found only {DeleteToolNames().Count()} delete tools");
    }

    /// <summary>
    /// AK-8/AK-11/AK-16: with a client that throws on every call, every tool answers with <c>ERROR:</c>
    /// (delete tools alternatively with a response by AK-2/AK-6) instead of the generic MCP error,
    /// and no response contains the old <c>Inner:</c> suffix.
    /// </summary>
    /// <param name="toolName">The MCP tool name.</param>
    [Theory]
    [MemberData(nameof(ToolNames))]
    public async Task Tool_WhenClientThrows_ReturnsErrorInCommonFormat(string toolName)
    {
        var client = FakeClient.Create(_ => throw new HttpRequestException("boom", null, HttpStatusCode.InternalServerError));

        var result = await InvokeAsync(toolName, client.Proxy, CancellationToken.None);

        Assert.StartsWith("ERROR: ", result);
        Assert.DoesNotContain("Inner:", result);
        if (client.Calls > 0)
            Assert.Contains(toolName.StartsWith("delete_", StringComparison.Ordinal)
                ? "(HTTP 500: HttpRequestException: boom)"
                : "API error: HTTP 500: HttpRequestException: boom", result);
    }

    /// <summary>AK-8/AK-9: the operation part of the error follows the template of the tool's kind.</summary>
    /// <param name="toolName">The MCP tool name.</param>
    [Theory]
    [MemberData(nameof(ToolNames))]
    public async Task Tool_WhenClientThrows_NamesTheOperation(string toolName)
    {
        var client = FakeClient.Create(_ => throw new HttpRequestException("boom", null, HttpStatusCode.InternalServerError));

        var result = await InvokeAsync(toolName, client.Proxy, CancellationToken.None);
        if (client.Calls == 0)
            return; // rejected by input validation before calling the API (AK-13)

        var expected = toolName.Split('_')[0] switch
        {
            "list" => "ERROR: Could not list ",
            "get" when toolName != "get_token" => "ERROR: Could not load ",
            "create" when toolName != "create_receipt" => "ERROR: Could not create ",
            "update" => "ERROR: Could not update ",
            "delete" => "ERROR: It is unclear whether ",
            _ => "ERROR: Could not "
        };
        Assert.StartsWith(expected, result);
        if (!toolName.StartsWith("delete_", StringComparison.Ordinal))
            Assert.Matches(@"^ERROR: [^\n]+\. API error: ", result);
    }

    /// <summary>AK-15: a cancellation by the caller is passed on by every tool that called the API.</summary>
    /// <param name="toolName">The MCP tool name.</param>
    [Theory]
    [MemberData(nameof(ToolNames))]
    public async Task Tool_WhenCallerCancels_PassesOnCancellation(string toolName)
    {
        using var cts = new CancellationTokenSource();
        var client = FakeClient.Create(_ =>
        {
            cts.Cancel();
            throw new OperationCanceledException(cts.Token);
        });

        var exception = await Record.ExceptionAsync(() => InvokeAsync(toolName, client.Proxy, cts.Token));

        if (client.Calls > 0)
            Assert.IsAssignableFrom<OperationCanceledException>(exception);
    }

    /// <summary>AK-1: a successful delete reports the tool's success text and does not re-read.</summary>
    /// <param name="toolName">The delete tool name.</param>
    [Theory]
    [MemberData(nameof(DeleteToolNames))]
    public async Task DeleteTool_WhenDeleteSucceeds_ReportsSuccessWithoutReRead(string toolName)
    {
        var client = FakeClient.Create(m => m.Name.StartsWith("Delete", StringComparison.Ordinal)
            ? null
            : throw new Xunit.Sdk.XunitException($"{m.Name} must not be called."));

        var result = await InvokeAsync(toolName, client.Proxy, CancellationToken.None);

        Assert.Matches(@"^[A-Z][\w -]+ with ID 42 (has|have) been (deleted|moved to the wastebasket)\.$", result);
        Assert.Equal(1, client.Calls);
    }

    /// <summary>AK-6: DELETE answers 404 and the re-read finds nothing → "does not exist", no ERROR.</summary>
    /// <param name="toolName">The delete tool name.</param>
    [Theory]
    [MemberData(nameof(DeleteToolNames))]
    public async Task DeleteTool_When404AndNotFound_ReportsDoesNotExist(string toolName)
    {
        var client = FakeClient.Create(m => m.Name.StartsWith("Delete", StringComparison.Ordinal)
            ? throw new HttpRequestException("HTTP 404 (Not Found): {\"detail\":\"Not found.\"}", null, HttpStatusCode.NotFound)
            : null);

        var result = await InvokeAsync(toolName, client.Proxy, CancellationToken.None);

        Assert.Matches(@"^[A-Z][\w -]+ with ID 42 (does|do) not exist \(nothing to delete\)\.$", result);
    }

    /// <summary>AK-2: DELETE fails (500) and the re-read finds nothing → success text with a note.</summary>
    /// <param name="toolName">The delete tool name.</param>
    [Theory]
    [MemberData(nameof(DeleteToolNames))]
    public async Task DeleteTool_WhenErrorAndGone_ReportsSuccessWithNote(string toolName)
    {
        var client = FakeClient.Create(m => m.Name.StartsWith("Delete", StringComparison.Ordinal)
            ? throw new HttpRequestException("HTTP 500 (Internal Server Error): boom", null, HttpStatusCode.InternalServerError)
            : null);

        var result = await InvokeAsync(toolName, client.Proxy, CancellationToken.None);

        Assert.Matches(
            @"^[A-Z][\w -]+ with ID 42 (has|have) been (deleted|moved to the wastebasket)\. Note: the API reported an error while deleting " +
            @"\(HttpRequestException: HTTP 500 \(Internal Server Error\): boom\), but re-reading shows it no longer exists\.$", result);
    }

    /// <summary>AK-3/EC-2: DELETE fails (500 or 404) and the resource still exists → ERROR "was not deleted and still exists".</summary>
    /// <param name="toolName">The delete tool name.</param>
    [Theory]
    [MemberData(nameof(DeleteToolNames))]
    public async Task DeleteTool_WhenErrorAndStillExists_ReturnsError(string toolName)
    {
        var entityType = UnwrapTask(ReadMethodOf(toolName).ReturnType);
        foreach (var status in new[] { HttpStatusCode.InternalServerError, HttpStatusCode.NotFound })
        {
            var client = FakeClient.Create(m => m.Name.StartsWith("Delete", StringComparison.Ordinal)
                ? throw new HttpRequestException($"HTTP {(int)status} ({status}): in use", null, status)
                : Activator.CreateInstance(entityType));

            var result = await InvokeAsync(toolName, client.Proxy, CancellationToken.None);

            Assert.Matches(
                $@"^ERROR: [A-Z][\w -]+ with ID 42 (was|were) not deleted and still exists?\. API error: HttpRequestException: HTTP {(int)status} \({status}\): in use$",
                result);
        }
    }

    /// <summary>AK-4/EC-3: DELETE fails and the re-read fails as well → ERROR "unclear", both errors named.</summary>
    /// <param name="toolName">The delete tool name.</param>
    [Theory]
    [MemberData(nameof(DeleteToolNames))]
    public async Task DeleteTool_WhenErrorAndReReadFails_ReturnsUnclear(string toolName)
    {
        var client = FakeClient.Create(m => m.Name.StartsWith("Delete", StringComparison.Ordinal)
            ? throw new TaskCanceledException("timeout")
            : throw new HttpRequestException("network down"));

        var result = await InvokeAsync(toolName, client.Proxy, CancellationToken.None);

        Assert.Matches(@"^ERROR: It is unclear whether [A-Z][\w -]+ with ID 42 (was|were) deleted\. ", result);
        Assert.Contains("(TaskCanceledException: timeout)", result);
        Assert.Contains("(HttpRequestException: network down)", result);
    }

    /// <summary>AK-5: 401/403 on DELETE → no re-read, English ERROR naming the status code.</summary>
    /// <param name="toolName">The delete tool name.</param>
    [Theory]
    [MemberData(nameof(DeleteToolNames))]
    public async Task DeleteTool_WhenAuthenticationFails_ReturnsErrorWithoutReRead(string toolName)
    {
        foreach (var status in new[] { 401, 403 })
        {
            var client = FakeClient.Create(m => m.Name.StartsWith("Delete", StringComparison.Ordinal)
                ? throw new UnauthorizedAccessException(
                    $"Authentifizierung fehlgeschlagen (HTTP {status}). Bitte prüfen Sie Ihren API-Token.")
                : throw new Xunit.Sdk.XunitException($"{m.Name} must not be called."));

            var result = await InvokeAsync(toolName, client.Proxy, CancellationToken.None);

            Assert.Matches(
                $@"^ERROR: [A-Z][\w -]+ with ID 42 (was|were) not deleted\. Authentication failed \(HTTP {status}\)\. Please check the API token\.$",
                result);
            Assert.Equal(1, client.Calls);
        }
    }

    /// <summary>AK-7: a resource returned with a deletion marker counts as deleted (success with note).</summary>
    /// <param name="toolName">The delete tool name.</param>
    [Theory]
    [MemberData(nameof(WastebasketToolNames))]
    public async Task DeleteTool_WhenErrorAndInWastebasket_ReportsSuccessWithNote(string toolName)
    {
        var entityType = UnwrapTask(ReadMethodOf(toolName).ReturnType);
        var deletedBy = entityType.GetProperty("DeletedBy");
        Assert.NotNull(deletedBy);

        foreach (var status in new[] { HttpStatusCode.InternalServerError, HttpStatusCode.NotFound })
        {
            var client = FakeClient.Create(m =>
            {
                if (m.Name.StartsWith("Delete", StringComparison.Ordinal))
                    throw new HttpRequestException($"HTTP {(int)status} ({status}): boom", null, status);
                var entity = Activator.CreateInstance(entityType)!;
                deletedBy!.SetValue(entity, "https://easyverein.com/api/v2.0/member/1");
                return entity;
            });

            var result = await InvokeAsync(toolName, client.Proxy, CancellationToken.None);

            Assert.Matches(
                @"^[A-Z][\w -]+ with ID 42 (has|have) been (deleted|moved to the wastebasket)\. Note: the API reported an error while deleting ",
                result);
        }
    }

    /// <summary>AK-7: exactly the resources with a deletion marker are covered by the wastebasket test.</summary>
    [Fact]
    public void WastebasketTools_MatchTheEntitiesWithDeletionMarker()
    {
        var withMarker = DeleteToolNames().Select(o => (string)o[0])
            .Where(n => UnwrapTask(ReadMethodOf(n).ReturnType).GetProperty("DeletedBy") is not null)
            .OrderBy(n => n);

        Assert.Equal(WastebasketDeleteTools.OrderBy(n => n), withMarker);
    }

    /// <summary>Gets <c>T</c> of a <c>Task&lt;T&gt;</c>.</summary>
    /// <param name="type">The task type.</param>
    /// <returns>The result type.</returns>
    private static Type UnwrapTask(Type type) => type.GetGenericArguments().Single();

    /// <summary>
    /// A fake <see cref="IEasyVereinApiClient"/>: every method call is answered by a handler, which
    /// returns the result value or throws; the result is wrapped in a (faulted) task.
    /// </summary>
    public class FakeClient : DispatchProxy
    {
        /// <summary>The handler answering each call.</summary>
        private Func<MethodInfo, object?> _handler = _ => null;

        /// <summary>Gets the number of calls made to the client.</summary>
        public int Calls { get; private set; }

        /// <summary>Gets the client as <see cref="IEasyVereinApiClient"/>.</summary>
        public IEasyVereinApiClient Proxy => (IEasyVereinApiClient)(object)this;

        /// <summary>Creates a fake client.</summary>
        /// <param name="handler">Returns the result of a call or throws.</param>
        /// <returns>The fake client.</returns>
        public static FakeClient Create(Func<MethodInfo, object?> handler)
        {
            var proxy = (FakeClient)(object)Create<IEasyVereinApiClient, FakeClient>();
            proxy._handler = handler;
            return proxy;
        }

        /// <summary>Answers a call via the handler, as a task of the method's return type.</summary>
        /// <param name="targetMethod">The called method.</param>
        /// <param name="args">The arguments.</param>
        /// <returns>The (possibly faulted) task.</returns>
        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            Calls++;
            var returnType = targetMethod!.ReturnType;
            var resultType = returnType.IsGenericType ? returnType.GetGenericArguments()[0] : null;
            try
            {
                var value = _handler(targetMethod);
                if (resultType is null)
                    return Task.CompletedTask;
                return typeof(Task).GetMethod(nameof(Task.FromResult))!.MakeGenericMethod(resultType)
                    .Invoke(null, [value]);
            }
            catch (Exception ex) when (ex is not Xunit.Sdk.XunitException)
            {
                if (resultType is null)
                    return ex is OperationCanceledException { CancellationToken.IsCancellationRequested: true } oce
                        ? Task.FromCanceled(oce.CancellationToken)
                        : Task.FromException(ex);
                return typeof(Task).GetMethods()
                    .Single(m => m.Name == nameof(Task.FromException) && m.IsGenericMethod)
                    .MakeGenericMethod(resultType).Invoke(null, [ex]);
            }
        }
    }
}
