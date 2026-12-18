public sealed class AuthService(IUserRepository users, ICredentialRepository credentials, IMfaConfigRepository configs, IMfaChallengeRepository challenges, ISessionRepository sessions, CredentialService passwords, SessionService session, MfaService mfa) : IAuthService
{
    public async Task<Grant?> Login(LoginRequestDto input, SessionInput existing, CancellationToken ct)
    {
        if (input.Mail.Length > 320 || input.Password.Length > 1024) return null;
        var node = await users.ByMail(input.Mail.Trim().ToLowerInvariant(), ct);
        var item = await passwords.Verify(node?.Id, input.Password, ct);
        if (node == null || item == null) return null;
        await Logout(existing, ct);
        if (await configs.ByUser(node.Id, ct) != null) return await mfa.Start(item, input.RememberMe, ct);
        return await session.Begin(node.ToDto(false), item.SecurityStamp, input.RememberMe, ct);
    }
    public async Task<Grant?> Verify(string code, string? challenge, CancellationToken ct)
    {
        var pending = await mfa.Verify(challenge, code, ct);
        if (pending == null || (await credentials.ByUser(pending.UserId, ct))?.SecurityStamp != pending.SecurityStamp) return null;
        var node = await users.ById(pending.UserId, ct);
        return node == null ? null : await session.Begin(node.ToDto(true), pending.SecurityStamp, pending.Remember, ct);
    }
    public async Task Logout(SessionInput input, CancellationToken ct)
    {
        await session.Logout(input.Refresh, input.Sid, ct);
        await mfa.Cancel(input.Challenge, ct);
    }
    public async Task<bool> ChangePassword(Guid id, PasswordChangeDto input, CancellationToken ct)
    {
        var current = await passwords.Verify(id, input.CurrentPassword, ct);
        if (current == null || !await passwords.Change(current, input.NewPassword, ct)) return false;
        // Stamp changed atomically with the hash. Old sessions are invalid even if cleanup fails.
        await sessions.Revoke(id, current.SecurityStamp, ct);
        await challenges.Revoke(id, current.SecurityStamp, ct);
        return true;
    }
}
