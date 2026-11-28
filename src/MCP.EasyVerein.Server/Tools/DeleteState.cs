namespace MCP.EasyVerein.Server.Tools;

/// <summary>The state of a resource when it is re-read after a failed delete (US-0076).</summary>
internal enum DeleteState
{
    /// <summary>The resource still exists and is not in the wastebasket.</summary>
    Exists,

    /// <summary>The API reports the resource as not found.</summary>
    NotFound,

    /// <summary>The resource is returned with a deletion marker (e.g. <c>_deletedBy</c>), i.e. it is in the wastebasket.</summary>
    InWastebasket
}
