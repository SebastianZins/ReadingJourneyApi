public static class UserMapping
{
    public static UserDto ToDto(this User user, bool mfa)
    {
        return new(user.Id, user.Name, user.Mail, mfa);
    }
}
