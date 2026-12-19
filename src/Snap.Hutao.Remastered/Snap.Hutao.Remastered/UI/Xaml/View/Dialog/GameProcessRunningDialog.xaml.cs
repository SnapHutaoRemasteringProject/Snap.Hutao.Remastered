// Copyright (c) DGP Studio. All rights reserved.
// Licensed under the MIT license.

using Microsoft.UI.Xaml.Controls;

namespace Snap.Hutao.Remastered.UI.Xaml.View.Dialog;

/// <summary>
/// Asks whether to end the game process that blocks an update or verify.
/// Cancel is the default button, so Enter never ends the game.
/// </summary>
public sealed partial class GameProcessRunningDialog : ContentDialog
{
    [GeneratedConstructor(InitializeComponent = true)]
    public partial GameProcessRunningDialog(IServiceProvider serviceProvider);
}
