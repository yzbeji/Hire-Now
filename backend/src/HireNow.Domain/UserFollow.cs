namespace HireNow.Domain;
public class UserFollow
{
    public long Id { get; set; }
    public string FollowerUserId { get; set; } = null!; //buyer
    public string FollowedUserId { get; set; } = null!; //seller

}