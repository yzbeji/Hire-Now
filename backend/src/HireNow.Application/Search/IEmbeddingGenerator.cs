namespace HireNow.Application.Search;

public interface IEmbeddingGenerator
{
    string ModelVersion { get; }
    float[] Generate(string text);
}
