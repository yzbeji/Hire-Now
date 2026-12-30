using HireNow.Application.Search;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using Microsoft.ML.Tokenizers;

namespace HireNow.Infrastructure.Search;

internal sealed class MiniLmGenerator : IEmbeddingGenerator, IDisposable
{
    private readonly BertTokenizer tokenizer;
    private readonly InferenceSession session;
    public string ModelVersion => "all-MiniLM-L6-v2-1110a243-v1";

    public MiniLmGenerator(string directory)
    {
        tokenizer = BertTokenizer.Create(Path.Combine(directory, "vocab.txt"), new BertOptions
        {
            LowerCaseBeforeTokenization = true,
            RemoveNonSpacingMarks = true,
            ApplyBasicTokenization = true
        });
        using var options = new SessionOptions { IntraOpNumThreads = 2 };
        session = new InferenceSession(Path.Combine(directory, "model.onnx"), options);
    }

    public float[] Generate(string text)
    {
        // Each token gets a vocabulary ID
        long[] tokenIds = tokenizer.EncodeToIds(
            text,
            maxTokenCount: 256,
            addSpecialTokens: true,
            normalizedText: out _,
            charsConsumed: out _,
            considerPreTokenization: true,
            considerNormalization: true)
            .Select(id => (long)id)
            .ToArray();

        int[] inputShape = [1, tokenIds.Length];
        long[] attentionMask = Enumerable.Repeat(1L, tokenIds.Length).ToArray();
        long[] tokenTypeIds = new long[tokenIds.Length];    // all zeros

        NamedOnnxValue[] inputs =
        [
            NamedOnnxValue.CreateFromTensor("input_ids", new DenseTensor<long>(tokenIds, inputShape)),
            NamedOnnxValue.CreateFromTensor("attention_mask", new DenseTensor<long>(attentionMask, inputShape)),
            NamedOnnxValue.CreateFromTensor("token_type_ids", new DenseTensor<long>(tokenTypeIds, inputShape))
        ];

        // The first model output contains one 384-dimensional vector per token
        using var outputs = session.Run(inputs);
        Tensor<float> tokenEmbeddings = outputs.First().AsTensor<float>();

        float[] embedding = new float[384];
        for (int tokenIndex = 0; tokenIndex < tokenIds.Length; tokenIndex++)
        {
            for (int dimension = 0; dimension < embedding.Length; dimension++)
            {
                embedding[dimension] += tokenEmbeddings[0, tokenIndex, dimension];
            }
        }

        // Euclidian norm
        float vectorLength = MathF.Sqrt(embedding.Sum(x => x * x));

        if (!float.IsFinite(vectorLength) || vectorLength == 0)
        {
            throw new InvalidDataException("MiniLM returned an invalid embedding.");
        }

        for (int dimension = 0; dimension < embedding.Length; dimension++)
        {
            embedding[dimension] /= vectorLength;
        }

        return embedding;
    }

    public void Dispose() => session.Dispose();
}
