namespace Cisharpai.Rag.Reranking;

/// <summary>
/// Configuration options for <see cref="ChatModelReranker"/>.
/// </summary>
public sealed class ChatModelRerankerOptions
{
    internal const string DefaultSystemPrompt =
        "You are a document relevance scorer. Given a query and a list of documents, " +
        "rate each document's relevance to the query on a scale from 0.0 (completely irrelevant) " +
        "to 1.0 (perfectly relevant). Return your scores as a JSON object with a single " +
        "\"results\" array, where each element has \"index\" (the document's zero-based position) " +
        "and \"relevance_score\" (a number between 0.0 and 1.0). " +
        "Score every document. Order the array by relevance_score descending.";

    /// <summary>
    /// System prompt used to instruct the model. Override for domain-specific scoring criteria.
    /// </summary>
    public string SystemPrompt { get; set; } = DefaultSystemPrompt;

    /// <summary>
    /// Temperature for the scoring request. Defaults to 0 for deterministic output.
    /// </summary>
    public double Temperature { get; set; }

    /// <summary>
    /// Optional model override. When set, this takes precedence over <see cref="Models.RerankRequest.Model"/>
    /// and the chat client's default model.
    /// </summary>
    public string? Model { get; set; }

    internal ChatModelRerankerOptions Snapshot() => new()
    {
        SystemPrompt = SystemPrompt,
        Temperature = Temperature,
        Model = Model
    };
}
