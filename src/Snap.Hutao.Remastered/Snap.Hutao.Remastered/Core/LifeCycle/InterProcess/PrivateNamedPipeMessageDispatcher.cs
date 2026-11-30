// Copyright (c) DGP Studio. All rights reserved.
// Licensed under the MIT license.

using Snap.Hutao.Remastered.Factory.Process;

namespace Snap.Hutao.Remastered.Core.LifeCycle.InterProcess;

[Service(ServiceLifetime.Singleton)]
public sealed partial class PrivateNamedPipeMessageDispatcher
{
    private readonly IServiceProvider serviceProvider;

    [GeneratedConstructor]
    public partial PrivateNamedPipeMessageDispatcher(IServiceProvider serviceProvider);

    public void RedirectedActivation(HutaoActivationArguments? args)
    {
        if (args is null)
        {
            return;
        }

        serviceProvider.GetRequiredService<IAppActivation>().RedirectedActivate(args);
    }

    public void ExitApplication()
    {
        if (XamlApplicationLifetime.Exiting)
        {
            return;
        }

        // The UI thread waits for pipe shutdown when it disposes the container.
        // Queue App.Exit so the listener never waits on the UI dispatcher.
        try
        {
            // Cannot access a disposed object. Object name: 'IServiceProvider'.
            ITaskContext taskContext = serviceProvider.GetRequiredService<ITaskContext>();
            App app = serviceProvider.GetRequiredService<App>();
            taskContext.InvokeOnMainThreadAsync(app.Exit).SafeForget();
        }
        catch
        {
            ProcessFactory.KillCurrent();
        }
    }
}