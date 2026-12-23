using Cisharpai.StructuredOutput.Contracts;

namespace Cisharpai.Tests.StructuredOutput.Contracts;

[TestFixture]
public class SupportedKeywordsTests
{
    [TestCase("type")]
    [TestCase("properties")]
    [TestCase("required")]
    [TestCase("items")]
    [TestCase("additionalProperties")]
    [TestCase("anyOf")]
    [TestCase("$ref")]
    [TestCase("const")]
    [TestCase("enum")]
    public void Structural_ContainsExpectedKeyword(string keyword)
    {
        Assert.That(SupportedKeywords.IsStructural(keyword), Is.True);
    }

    [TestCase("title")]
    [TestCase("description")]
    [TestCase("default")]
    [TestCase("$schema")]
    [TestCase("$id")]
    [TestCase("$comment")]
    [TestCase("definitions")]
    [TestCase("$defs")]
    public void Annotation_ContainsExpectedKeyword(string keyword)
    {
        Assert.That(SupportedKeywords.IsRecognized(keyword), Is.True);
        Assert.That(SupportedKeywords.IsStructural(keyword), Is.False);
    }

    [TestCase("minLength")]
    [TestCase("maxLength")]
    [TestCase("pattern")]
    [TestCase("minimum")]
    [TestCase("maximum")]
    [TestCase("oneOf")]
    [TestCase("allOf")]
    [TestCase("not")]
    [TestCase("if")]
    [TestCase("then")]
    [TestCase("else")]
    public void Unsupported_Keywords_AreNotRecognized(string keyword)
    {
        Assert.That(SupportedKeywords.IsRecognized(keyword), Is.False);
    }

    [Test]
    public void All_ContainsBothStructuralAndAnnotation()
    {
        Assert.Multiple(() =>
        {
            foreach (var keyword in SupportedKeywords.Structural)
                Assert.That(SupportedKeywords.All.Contains(keyword), Is.True,
                    $"All should contain structural keyword '{keyword}'");

            foreach (var keyword in SupportedKeywords.Annotation)
                Assert.That(SupportedKeywords.All.Contains(keyword), Is.True,
                    $"All should contain annotation keyword '{keyword}'");
        });
    }

    [Test]
    public void Structural_And_Annotation_AreDisjoint()
    {
        var overlap = SupportedKeywords.Structural
            .Intersect(SupportedKeywords.Annotation)
            .ToList();

        Assert.That(overlap, Is.Empty,
            $"Structural and Annotation overlap: {string.Join(", ", overlap)}");
    }

    [Test]
    public void Structural_CannotCastToHashSet()
    {
        Assert.That(SupportedKeywords.Structural, Is.Not.InstanceOf<HashSet<string>>(),
            "Structural must not be castable to a mutable HashSet");
    }

    [Test]
    public void Annotation_CannotCastToHashSet()
    {
        Assert.That(SupportedKeywords.Annotation, Is.Not.InstanceOf<HashSet<string>>(),
            "Annotation must not be castable to a mutable HashSet");
    }

    [Test]
    public void All_CannotCastToHashSet()
    {
        Assert.That(SupportedKeywords.All, Is.Not.InstanceOf<HashSet<string>>(),
            "All must not be castable to a mutable HashSet");
    }
}
