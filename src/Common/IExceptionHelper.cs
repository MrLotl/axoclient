namespace AxoClient.Common
{
    public interface IExceptionHelper
    {
        Task<TextRef> Describe(Exception exception);
    }
}
