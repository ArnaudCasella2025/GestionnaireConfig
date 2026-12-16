using GestionnaireConfig.Core.Models;

namespace GestionnaireConfig.Core.Services;

public enum StepStatus
{
    Pending,
    Running,
    Success,
    Warning,
    Error,
    Skipped
}

public sealed record StepOutcome(StepStatus Status, string Message)
{
    public static StepOutcome Ok(string message) => new(StepStatus.Success, message);
    public static StepOutcome Warn(string message) => new(StepStatus.Warning, message);
}

/// <summary>Une étape affichée dans le journal de déploiement (vert = OK, rouge = erreur).</summary>
public sealed class DeployStep : Observable
{
    private StepStatus _status = StepStatus.Pending;
    private string _message = "";

    public DeployStep(string title, Func<CancellationToken, Task<StepOutcome>>? execute = null)
    {
        Title = title;
        Execute = execute;
    }

    /// <summary>Étape qui peut afficher son avancement en direct (texte remplaçant « En cours… »).</summary>
    public DeployStep(string title, Func<Action<string>, CancellationToken, Task<StepOutcome>> execute)
    {
        Title = title;
        Execute = ct => execute(Report, ct);
    }

    private long _lastReportTicks;

    /// <summary>Met à jour le message pendant l'exécution (limité à ~5 rafraîchissements par seconde).</summary>
    public void Report(string message)
    {
        var now = Environment.TickCount64;
        if (now - Interlocked.Read(ref _lastReportTicks) < 200 && !message.StartsWith("Copie 100 %")) return;
        Interlocked.Exchange(ref _lastReportTicks, now);
        if (Status == StepStatus.Running) Message = message;
    }

    public string Title { get; }
    public Func<CancellationToken, Task<StepOutcome>>? Execute { get; }
    public StepStatus Status { get => _status; set => Set(ref _status, value); }
    public string Message { get => _message; set => Set(ref _message, value); }

    /// <summary>Exécute l'étape et capture toute exception en statut Erreur.</summary>
    public async Task<bool> RunAsync(CancellationToken ct)
    {
        if (Execute is null) return true;
        Status = StepStatus.Running;
        Message = "En cours…";
        try
        {
            var outcome = await Task.Run(() => Execute(ct), ct);
            Status = outcome.Status;
            Message = outcome.Message;
        }
        catch (OperationCanceledException)
        {
            Status = StepStatus.Error;
            Message = "Annulé.";
        }
        catch (Exception ex)
        {
            Status = StepStatus.Error;
            Message = ex.Message;
        }
        return Status != StepStatus.Error;
    }

    public static DeployStep Done(string title, StepStatus status, string message) =>
        new(title) { Status = status, Message = message };
}
