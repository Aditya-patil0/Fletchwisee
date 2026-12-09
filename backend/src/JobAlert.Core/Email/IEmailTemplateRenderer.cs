namespace JobAlert.Core.Email;

public interface IEmailTemplateRenderer
{
    /// <summary>Renders the HTML and plain-text bodies for the model's plan.</summary>
    /// <exception cref="ArgumentException">Unknown plan code. A caller should treat this as a permanent failure.</exception>
    RenderedEmail Render(EmailTemplateModel model);
}
