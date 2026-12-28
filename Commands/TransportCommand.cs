using LoupixDeck.Plugin.MediaSession.Windows;
using LoupixDeck.PluginSdk;

namespace LoupixDeck.Plugin.MediaSession.Commands;

internal enum TransportAction { Next, Previous }

internal sealed class TransportCommand(MediaSessionService service, TransportAction action) : IPluginCommand
{
    public ButtonTargets SupportedTargets => ButtonTargets.TouchButton | ButtonTargets.SimpleButton;

    public CommandDescriptor Descriptor { get; } = new()
    {
        CommandName = $"MediaSession.{action}",
        Icon = action == TransportAction.Next ? "\U000F04AD" : "\U000F04AE",
        DisplayName = action == TransportAction.Next ? "Next" : "Previous",
        Group = "Media Session",
        ButtonLayout = new()
        {
            Mode = ButtonLayoutMode.Custom,
            Layers =
            [
                new() { Kind = ButtonLayerKind.Symbol, IconScale = 0.5, OffsetY = -12 },
                new() { Kind = ButtonLayerKind.Text, TextSize = 12, BoxWidth = 86, BoxHeight = 20, OffsetY = 26 }
            ]
        }
    };

    public Task Execute(CommandContext ctx) => service.SkipAsync(next: action == TransportAction.Next);
}
