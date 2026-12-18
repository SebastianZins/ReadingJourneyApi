public sealed class UserService(IUserRepository users, ICredentialRepository credentials, IMfaConfigRepository configs, CredentialService passwords, MfaService mfa)
{
    public Task CheckGraph(CancellationToken ct) => users.Check(ct);
    public async Task<UserDto?> Profile(Guid id, CancellationToken ct)
    {
        var node = await users.ById(id, ct);
        return node?.ToDto(await configs.ByUser(id, ct) != null);
    }
    public async Task Create(string name, string mail, string password, string? secret, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(name) || mail.Length > 320 || !new System.ComponentModel.DataAnnotations.EmailAddressAttribute().IsValid(mail)) throw new ArgumentException("Invalid name or mail");
        var node = new User { Name = name.Trim(), Mail = mail.Trim().ToLowerInvariant() };
        await passwords.Create(node.Id, password, ct);
        MfaConfig? config = null;
        try
        {
            config = await mfa.Setup(node.Id, secret, ct);
            await users.Create(node, ct);
        }
        catch
        {
            var credential = await credentials.ByUser(node.Id, CancellationToken.None);
            if (credential != null) await credentials.DeleteAsync(credential.Id, CancellationToken.None);
            if (config != null) await configs.DeleteAsync(config.Id, CancellationToken.None);
            throw;
        }
    }
}
