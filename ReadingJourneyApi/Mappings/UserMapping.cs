public static class UserMapping
{
    public static UserDto ToDto(this User user, bool mfa) => new(user.Id, user.Name, user.Mail, mfa);
}
