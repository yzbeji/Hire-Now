# Hire-Now hybrid search

[SearchRanker](../backend/src/HireNow.Application/Search/SearchRanker.cs) scores words and meaning independently, then combines their scores with 80% weight on meaning and 20% on words.

## 1. Prepare listing vectors

The [worker](../backend/src/HireNow.Infrastructure/Search/EmbeddingWorker.cs) scans visible listings in batches of 32 and waits 30 seconds between passes or retries. It hashes the UTF-8 text `title\ncategory\ndescription` with SHA-256. A missing row, changed hash or new model version triggers generation. Price changes alone do not.

The API runs [MiniLM](../backend/src/HireNow.Infrastructure/Search/MiniLmGenerator.cs) locally through ONNX. The BERT tokenizer lowercases text, strips accent marks and limits each input to 256 tokens including special tokens. For one unpadded sequence, all attention flags are 1 and segment IDs are 0.

Sum the token vectors and normalize to unit length.

$$
s = \sum_i t_i, \qquad v = s / \|s\|_2, \qquad \|s\|_2 = \sqrt{\sum_j s_j^2}
$$

Normalizing the sum gives the same direction as normalizing the mean. Reject zero or nonfinite lengths. SQL Server stores one vector per listing and model version as `384 × 4 = 1,536` bytes. Each batch saves together. Updates check the original hash to detect concurrent changes.

## 2. Select candidates

React waits 300 ms after typing and calls `GET /services?q=...`. The API trims the query and keeps up to 100 characters. Only published, unhidden listings from unsuspended sellers qualify. Empty queries return them by descending ID.

[PublicServiceData](../backend/src/HireNow.Infrastructure/Persistence/PublicServiceData.cs) embeds the query once using the same model. It falls back to keywords if the model is unavailable, inference fails, the query is shorter than three characters or it has no letters or digits. A left join keeps every eligible listing, including semantic matches with no shared words. Missing, stale or wrong-version vectors leave the listing eligible for keyword scoring.

## 3. Score keywords

Lowercase text and trim it. Replace punctuation with spaces except `+`, `#` and periods before letters or digits, preserving names like C# and ASP.NET. Keep the normalized phrase for exact title matching. Remove [stop words](../backend/src/HireNow.Application/Search/SearchRanker.cs) including “up” and deduplicate terms for keyword scoring. The model still receives the full trimmed query.

Each distinct term contributes once, using its strongest match.

| Match | Weight |
| --- | ---: |
| Whole title word | 1.00 |
| Whole category word | 0.75 |
| Whole description word or title prefix of at least three characters | 0.50 |
| No match | 0 |

Keyword relevance is the sum of term weights divided by the number of distinct query terms, including misses. With no terms it is zero. For “build an online shop”, a title of “Online shop development” and a description containing “build” earn `(0.5 + 1 + 1) / 3 ≈ 0.833`.

## 4. Score meaning

Read the stored bytes as floats. Unit vectors make cosine similarity a dot product.

$$
\cos(q,v) = \frac{q \cdot v}{\|q\|_2\|v\|_2} = \sum_j q_j v_j
$$

Missing or mismatched vectors, nonfinite results and similarities below **0.35** score zero. Without a qualifying semantic score, a listing needs an exact nonempty title match or keyword relevance of at least **0.30**. Weaker keyword matches can still refine semantic results.

## 5. Combine and sort

`score = 0.80 × cosine similarity + 0.20 × keyword relevance`

A semantic match of 0.90 with no shared words scores 0.72. A full title-word match with similarity 0.50 scores 0.60. When inference is unavailable, the common 0.20 factor preserves keyword order.

Sort descending by **exact title → combined score → similarity → listing ID**. React displays the API order.

## Examples

### Short searches

Look for plumbing repairs, logo creation and checkout analysis respectively.

```text
plumbing
```

```text
logo design
```

```text
checkout abandonment
```


### Natural language

Look for professional headshots and WordPress performance work respectively.

```text
I need a professional photo for LinkedIn
```

```text
Can someone speed up my WordPress site?
```


### Similar wording, different goals

Compare the first two searches for taking portraits versus editing existing ones. The next two should separate teaching Python from automating spreadsheet work.

```text
portrait photography
```

```text
retouch portraits
```

```text
Python lessons
```

```text
Python Excel automation
```

### Difficult semantic searches

Check the top three for spreadsheet automation and cloud spending reviews. A related result can still miss the precise task, such as merging files.

```text
I have hundreds of spreadsheets to combine
```

```text
reduce cloud costs
```
