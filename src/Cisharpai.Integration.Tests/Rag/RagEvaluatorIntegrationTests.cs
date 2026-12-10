using Cisharpai.Rag.Evaluation;
using Microsoft.Extensions.DependencyInjection;

namespace Cisharpai.Integration.Tests.Rag;

/// <summary>
/// Each LLM-as-judge evaluator must clearly separate a good RAG interaction from a bad one
/// on its own dimension when backed by a real model.
/// </summary>
public sealed class RagEvaluatorIntegrationTests
{
    private const string Question = "What is the capital of France?";
    private const string GoodAnswer = "The capital of France is Paris.";
    private const string RelevantContext = "Paris is the capital and most populous city of France.";
    private const string IrrelevantContext = "Photosynthesis converts sunlight into chemical energy in plants.";

    private ServiceProvider _provider = null!;
    private IChatCompletionClient _client = null!;

    [OneTimeSetUp]
    public void SetUp()
    {
        _provider = RagIntegrationClients.CreateOpenAiProvider();
        _client = _provider.GetRequiredService<IChatCompletionClient>();
    }

    [OneTimeTearDown]
    public async Task TearDown() => await _provider.DisposeAsync();

    [Test]
    public async Task Groundedness_SupportedAnswerScoresHigherThanFabricated()
    {
        var evaluator = new GroundednessEvaluator(_client);

        var good = await evaluator.EvaluateAsync(Question, GoodAnswer, [RelevantContext]);
        var bad = await evaluator.EvaluateAsync(Question,
            "The capital of France is Lyon, founded in 1802 by Napoleon.", [RelevantContext]);

        AssertSeparated(good, bad);
    }

    [Test]
    public async Task AnswerRelevance_OnTopicAnswerScoresHigherThanOffTopic()
    {
        var evaluator = new AnswerRelevanceEvaluator(_client);

        var good = await evaluator.EvaluateAsync(Question, GoodAnswer, [RelevantContext]);
        var bad = await evaluator.EvaluateAsync(Question,
            "Plants use chlorophyll to absorb light.", [RelevantContext]);

        AssertSeparated(good, bad);
    }

    [Test]
    public async Task ContextPrecision_RelevantContextScoresHigherThanIrrelevant()
    {
        var evaluator = new ContextPrecisionEvaluator(_client);

        var good = await evaluator.EvaluateAsync(Question, GoodAnswer, [RelevantContext]);
        var bad = await evaluator.EvaluateAsync(Question, GoodAnswer, [IrrelevantContext]);

        AssertSeparated(good, bad);
    }

    [Test]
    public async Task ContextRecall_CompleteContextScoresHigherThanMissingContext()
    {
        var evaluator = new ContextRecallEvaluator(_client);

        var good = await evaluator.EvaluateAsync(Question, GoodAnswer, [RelevantContext]);
        var bad = await evaluator.EvaluateAsync(Question, GoodAnswer, [IrrelevantContext]);

        AssertSeparated(good, bad);
    }

    private static void AssertSeparated(EvaluationScore good, EvaluationScore bad)
    {
        Assert.Multiple(() =>
        {
            Assert.That(good.Score, Is.GreaterThanOrEqualTo(0.7), $"Good rationale: {good.Rationale}");
            Assert.That(bad.Score, Is.LessThanOrEqualTo(0.3), $"Bad rationale: {bad.Rationale}");
            Assert.That(good.Rationale, Is.Not.Empty);
        });
    }
}
