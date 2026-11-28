using System.ComponentModel;
using MCP.EasyVerein.Domain.Entities;
using MCP.EasyVerein.Domain.Interfaces;
using MCP.EasyVerein.Domain.ValueObjects;
using ModelContextProtocol.Server;

namespace MCP.EasyVerein.Server.Tools;

/// <summary>
/// MCP tools for managing custom field collections (groups/tabs of user-defined fields) via the easyVerein API.
/// </summary>
[McpServerToolType]
public sealed class CustomFieldCollectionTools(IEasyVereinApiClient client)
{
    /// <summary>Lists custom field collections with optional filters and automatic pagination.</summary>
    [McpServerTool(Name = "list_custom_field_collections"), Description("List all custom field collections (groups/tabs of user-defined fields). Paged: limit (1-100, default 50) and page (from 1); the response holds items, totalCount and hasMore - request the next page while hasMore is true.")]
    public async Task<string> ListCustomFieldCollections(
        [Description("Comma-separated list of IDs filter")] string? idIn,
        [Description("Position filter")] int? position,
        [Description("Ordering (e.g. 'name' or '-position')")] string? ordering,
        [Description("Search terms")] string[]? search,
        [Description("Entries per page (1-100, default 50)")] int limit = PageRequest.DefaultLimit,
        [Description("Page number, starting at 1 (default 1)")] int page = PageRequest.FirstPage,
        CancellationToken ct = default)
    {
        try
        {
            var collections = await client.ListCustomFieldCollectionsAsync(idIn, position, ordering, search, ToolJson.ToPageRequest(limit, page), ct);
            return ToolJson.SerializePage(collections);
        }
        catch (Exception ex) when (ToolError.IsReported(ex, ct))
        {
            return ToolError.Format(ToolError.List("custom field collections"), ex);
        }
    }

    /// <summary>Retrieves a single custom field collection by its unique identifier.</summary>
    [McpServerTool(Name = "get_custom_field_collection"), Description("Retrieve a custom field collection by its ID")]
    public async Task<string> GetCustomFieldCollection(
        [Description("The ID of the custom field collection")] long id,
        CancellationToken ct)
    {
        try
        {
            var collection = await client.GetCustomFieldCollectionAsync(id, ct);
            return collection != null
                ? ToolJson.Serialize(collection)
                : $"Custom field collection with ID {id} not found.";
        }
        catch (Exception ex) when (ToolError.IsReported(ex, ct))
        {
            return ToolError.Format(ToolError.Load("Custom field collection", id), ex);
        }
    }

    /// <summary>Creates a new custom field collection in easyVerein.</summary>
    [McpServerTool(Name = "create_custom_field_collection"), Description("Create a new custom field collection (group/tab of user-defined fields)")]
    public async Task<string> CreateCustomFieldCollection(
        [Description("The collection name (required, max 200 chars)")] string name,
        [Description("Sort order of the collection")] int? orderSequence,
        [Description("Position within the member profile tab")] int? position,
        CancellationToken ct)
    {
        try
        {
            var collection = new CustomFieldCollection { Name = name };
            if (orderSequence.HasValue) collection.OrderSequence = orderSequence;
            if (position.HasValue) collection.Position = position;

            var created = await client.CreateCustomFieldCollectionAsync(collection, ct);
            return ToolJson.Serialize(created);
        }
        catch (Exception ex) when (ToolError.IsReported(ex, ct))
        {
            return ToolError.Format(ToolError.Create("custom field collection"), ex);
        }
    }

    /// <summary>Updates an existing custom field collection (PATCH — only provided fields are changed).</summary>
    [McpServerTool(Name = "update_custom_field_collection"), Description("Update a custom field collection (only provided fields are changed)")]
    public async Task<string> UpdateCustomFieldCollection(
        [Description("The ID of the custom field collection to update")] long id,
        [Description("New name")] string? name,
        [Description("New sort order")] int? orderSequence,
        [Description("New position")] int? position,
        CancellationToken ct)
    {
        try
        {
            var patch = new Dictionary<string, object>();
            if (HasValue(name)) patch[CustomFieldCollectionFields.Name] = name!;
            if (orderSequence.HasValue) patch[CustomFieldCollectionFields.OrderSequence] = orderSequence.Value;
            if (position.HasValue) patch[CustomFieldCollectionFields.Position] = position.Value;

            var updated = await client.UpdateCustomFieldCollectionAsync(id, patch, ct);
            return ToolJson.Serialize(updated);
        }
        catch (Exception ex) when (ToolError.IsReported(ex, ct))
        {
            return ToolError.Format(ToolError.Update("Custom field collection", id), ex);
        }
    }

    /// <summary>Deletes a custom field collection by its unique identifier.</summary>
    [McpServerTool(Name = "delete_custom_field_collection"), Description("Delete a custom field collection. Only authorized users are able to perform this action!")]
    public Task<string> DeleteCustomFieldCollection(
        [Description("The ID of the custom field collection to delete")] long id,
        CancellationToken ct) =>
        VerifiedDelete.RunAsync(
            new DeleteTarget($"Custom field collection with ID {id}"),
            () => client.DeleteCustomFieldCollectionAsync(id, ct),
            async () => VerifiedDelete.StateOf(await client.GetCustomFieldCollectionAsync(id, ct)),
            ct);

    /// <summary>Checks whether a string parameter has a real value (not null, empty, or the literal "null").</summary>
    private static bool HasValue(string? value) =>
        !string.IsNullOrEmpty(value) && !value.Equals("null", StringComparison.OrdinalIgnoreCase);
}
