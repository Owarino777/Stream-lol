namespace LoLWatch.Agent.Application;

internal enum CameraAction
{
    FollowPlayer, NextMode, ToggleAttachment, TogglePause, Backward, Forward, Faster, Slower,
    ToggleInterface, ToggleScoreboard, ToggleMinimap, ToggleHealthBars, ToggleFog
}

// Slots 1–5 belong to ORDER and 6–10 to CHAOS, in the order reported by the game.
internal readonly record struct CameraCommand(CameraAction Action, int Player = 0);

internal enum CameraOutcome { Success, Unsupported, Unavailable }

internal sealed record CameraResult(CameraOutcome Outcome, string Message)
{
    internal static readonly CameraResult Unsupported = new(CameraOutcome.Unsupported,
        "Commande non disponible pendant une observation en direct.");
    internal static readonly CameraResult Unavailable = new(CameraOutcome.Unavailable,
        "Commandes caméra indisponibles : la caméra se règle dans la fenêtre du jeu.");
    internal static CameraResult Success(string message) => new(CameraOutcome.Success, message);
}

internal interface IGameCamera
{
    // Unknown slots stay empty so that red team always starts at index 5.
    string[]? Champions => null;
    Task<bool> DetectAsync(CancellationToken ct);
    Task<CameraResult> ExecuteAsync(CameraCommand command, CancellationToken ct);
}
