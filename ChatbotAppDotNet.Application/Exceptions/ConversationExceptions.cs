namespace ChatbotAppDotNet.Application.Exceptions;

public sealed class ConversationConflictException(Exception innerException)
    : Exception("The conversation changed while the response was being generated.", innerException);

public sealed class ChatProviderException(Exception innerException)
    : Exception("The language model request failed.", innerException);

public sealed class ChatProviderTimeoutException(Exception innerException)
    : Exception("The language model request timed out.", innerException);
