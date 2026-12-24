namespace Application.Interfaces
{
    public interface IEmailSender
    {
        /// <summary>False until Smtp:Host and Smtp:From are configured.</summary>
        bool IsConfigured { get; }

        Task SendAsync(string to, string subject, string htmlBody);
    }
}
