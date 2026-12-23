using ReadingJourneyApi.Configuration;

namespace ReadingJourneyApi.Validators;

public sealed class PasswordValidator(IOptions<PasswordPolicy> settings)
{
    public bool Valid(string password)
    {
        return !string.IsNullOrWhiteSpace(password) && password.Length >= settings.Value.MinimumLength && password.Length <= settings.Value.MaximumLength;
    }
}
