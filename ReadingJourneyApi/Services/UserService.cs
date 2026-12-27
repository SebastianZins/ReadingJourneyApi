using ReadingJourneyApi.DTOs.V1.Auth;
using ReadingJourneyApi.DTOs.V1.User;
using ReadingJourneyApi.Helpers;
using ReadingJourneyApi.Interfaces.Repositories;
using ReadingJourneyApi.Mappings;
using ReadingJourneyApi.Models.Memgraph.Nodes;
using ReadingJourneyApi.Models.MongoDB;
using ReadingJourneyApi.Validators;

namespace ReadingJourneyApi.Services;

public sealed class UserService(
    IUserRepository users,
    IUserSettingsRepository settings,
    ICredentialRepository credentials,
    IMfaConfigRepository configs,
    CredentialService passwords,
    MfaService mfa,
    PasswordValidator validator,
    ILogger<UserService> logger
)
{
    public async Task<bool> Register(RegisterRequestDto data, CancellationToken ct)
    {
        if (
            !validator.Valid(data.Password)
            || data.Name.Any(char.IsControl)
            || data.Mail.Any(char.IsWhiteSpace)
        )
        {
            return false;
        }

        string mail = data.Mail.ToLowerInvariant();
        if (await users.ByMail(mail, ct) != null)
        {
            // Do the password work without modifying the existing account.
            await passwords.Verify(null, data.Password, ct);
            return true;
        }

        try
        {
            await Create(data.Name, mail, data.Password, null, ct);
        }
        catch (Neo4j.Driver.ClientException ex)
        {
            // A concurrent registration can win the unique mail constraint.
            if (await users.ByMail(mail, ct) == null)
            {
                throw;
            }

            logger.LogWarning("Concurrent registration conflict\n{StackTrace}", ErrorLog.Stack(ex));
        }
        return true;
    }

    public Task CheckGraph(CancellationToken ct)
    {
        return users.Check(ct);
    }

    public async Task<UserDto?> Profile(Guid id, CancellationToken ct)
    {
        User? node = await users.ById(id, ct);
        return node?.ToDto(await configs.ByUser(id, ct) != null);
    }

    public async Task<UserSettingsDto> Settings(Guid userId, CancellationToken ct)
    {
        UserSettings data = await settings.Get(userId, ct);
        return new(data.BookView, data.Theme);
    }

    public async Task<bool> UpdateSettings(
        Guid userId,
        UpdateUserSettingsDto changes,
        CancellationToken ct
    )
    {
        if (
            (changes.BookView == null && changes.Theme == null)
            || (changes.BookView is { } view && !Enum.IsDefined(view))
            || (changes.Theme is { } theme && !Enum.IsDefined(theme))
        )
        {
            return false;
        }

        await settings.Update(userId, changes, ct);
        return true;
    }

    public async Task Create(
        string name,
        string mail,
        string password,
        string? secret,
        CancellationToken ct = default
    )
    {
        if (
            string.IsNullOrWhiteSpace(name)
            || mail.Length > 320
            || !new System.ComponentModel.DataAnnotations.EmailAddressAttribute().IsValid(mail)
        )
        {
            throw new ArgumentException("Invalid name or mail");
        }

        User node = new() { Name = name.Trim(), Mail = mail.Trim().ToLowerInvariant() };
        await passwords.Create(node.Id, password, ct);
        MfaConfig? config = null;
        try
        {
            config = await mfa.Setup(node.Id, secret, ct);
            await settings.Create(node.Id, ct);
            await users.Create(node, ct);
        }
        catch
        {
            Credential? credential = await credentials.ByUser(node.Id, CancellationToken.None);
            if (credential != null)
            {
                await credentials.DeleteAsync(credential.Id, CancellationToken.None);
            }

            await settings.Delete(node.Id, CancellationToken.None);
            if (config != null)
            {
                await configs.DeleteAsync(config.Id, CancellationToken.None);
            }

            throw;
        }
    }
}
