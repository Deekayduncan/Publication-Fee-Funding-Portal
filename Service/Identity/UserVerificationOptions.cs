namespace Service.Identity;

public sealed class UserVerificationOptions
{
    public string BaseUrl { get; set; } = "";

    public string VerifyPath { get; set; } = "/api/Auth/verify";
}
