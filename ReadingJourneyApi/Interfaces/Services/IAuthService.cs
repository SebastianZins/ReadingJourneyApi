public interface IAuthService
{
    Task<Grant?> Login(LoginRequestDto input, SessionInput existing, CancellationToken ct);
    Task<Grant?> Verify(string code, string? challenge, CancellationToken ct);
    Task Logout(SessionInput input, CancellationToken ct);
    Task<bool> ChangePassword(Guid id, PasswordChangeDto input, CancellationToken ct);
}
