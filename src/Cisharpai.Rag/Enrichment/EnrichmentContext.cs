namespace Cisharpai.Rag.Enrichment;

/// <summary>
/// Document-level input for an <see cref="IChunkEnricher"/>. <see cref="ContextText"/> is the
/// stable part of every enrichment prompt (the full document or a window around the chunks) and
/// is kept separate from the per-chunk text so it can be placed in a cacheable prompt segment.
/// </summary>
/// <param name="DocumentId">The source document identifier.</param>
/// <param name="ContextText">The document text (or a window of it) used as context for every chunk.</param>
public sealed record EnrichmentContext(string DocumentId, string ContextText);
