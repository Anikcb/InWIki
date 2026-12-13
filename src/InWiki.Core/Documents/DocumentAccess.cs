namespace InWiki.Core.Documents;

/// <summary>Who can get answers from a document.</summary>
public enum DocumentVisibility
{
    /// <summary>Everyone who can sign in: handbooks, policies, guides.</summary>
    Everyone,

    /// <summary>Editors and Admins only: salary sheets, staff lists, contracts for everyone.</summary>
    Managers,

    /// <summary>One person only, like their own contract or salary letter.</summary>
    Person
}

/// <summary>
/// Who can use a document, as stored with every one of its passages in the vector database so the
/// search itself leaves out what the asker may not see.
/// </summary>
public sealed record DocumentAccess(DocumentVisibility Visibility, Guid? PersonId)
{
    public static readonly DocumentAccess Everyone = new(DocumentVisibility.Everyone, null);

    public static DocumentAccess Of(Document document) => new(document.Visibility, document.PersonId);
}

/// <summary>
/// What one asker's search may use: documents for everyone, documents for their role, and
/// documents for them personally. Comes from their sign-in, never from what they type.
/// </summary>
/// <param name="IncludeManagerDocuments">True for Editors and Admins.</param>
public sealed record SearchScope(Guid UserId, bool IncludeManagerDocuments)
{
    /// <summary>
    /// Whether a document is in this scope. Someone else's personal document is never in it, not even
    /// for an Admin: "what is my salary?" must find only the asker's own letter.
    /// </summary>
    public bool Allows(DocumentAccess access) => access.Visibility switch
    {
        DocumentVisibility.Everyone => true,
        DocumentVisibility.Managers => IncludeManagerDocuments,
        DocumentVisibility.Person => access.PersonId == UserId,
        _ => false,
    };
}
