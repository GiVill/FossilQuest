using System;
using System.Collections.Generic;

public interface ILLMClient
{
    bool IsBusy { get; }
    bool HasApiKey { get; }
    bool LastAnalysisSucceeded { get; }
    // Il metodo standard per chattare
    void SendChat(List<OllamaMessage> history, Action<string> onComplete);
    void Cancel();
}
