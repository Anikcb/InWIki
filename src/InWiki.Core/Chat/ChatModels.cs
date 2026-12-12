using InWiki.Core.Retrieval;

namespace InWiki.Core.Chat;

/// <summary>One earlier message in the conversation, used for follow-up questions.</summary>
public sealed record ChatTurn(bool FromUser, string Text);

/// <summary>A retrieved chunk with the number the model uses to cite it, as in [1].</summary>
public sealed record Source(int Number, RetrievedChunk Chunk);
