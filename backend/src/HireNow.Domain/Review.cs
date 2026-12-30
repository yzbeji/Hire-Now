namespace HireNow.Domain;

public class Review
{
    public int OrderId { get; set; }
    public Order Order { get; set; } = null!;
    public bool IsClientReview { get; set; }
    public int Stars { get; set; }
    public required string Comment { get; set; }
    public DateTime CreatedAt { get; set; }
}
