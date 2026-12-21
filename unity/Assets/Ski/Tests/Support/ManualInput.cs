using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Ski.Tests
{
    public sealed class ManualInput : IDisposable
    {
        public Keyboard Keyboard { get; private set; }
        public Mouse Mouse { get; private set; }
        public InputSettings.UpdateMode SavedUpdateMode { get; }

        readonly InputSettings.EditorInputBehaviorInPlayMode focus;
        readonly InputSettings.BackgroundBehavior background;
        readonly bool runInBackground, savedRunInBackground;
        readonly bool scriptPhysics;
        readonly SimulationMode savedSimulation;
        bool applied;

        public ManualInput(bool scriptPhysics = false, bool runInBackground = true, bool apply = true)
        {
            this.scriptPhysics = scriptPhysics;
            this.runInBackground = runInBackground;
            focus = InputSystem.settings.editorInputBehaviorInPlayMode;
            background = InputSystem.settings.backgroundBehavior;
            SavedUpdateMode = InputSystem.settings.updateMode;
            savedRunInBackground = Application.runInBackground;
            savedSimulation = Physics.simulationMode;
            if (apply) Apply();
        }

        public ManualInput Apply()
        {
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.updateMode = InputSettings.UpdateMode.ProcessEventsManually;
            if (runInBackground) Application.runInBackground = true;
            if (scriptPhysics) Physics.simulationMode = SimulationMode.Script;
            Keyboard = InputSystem.AddDevice<Keyboard>();
            Mouse = InputSystem.AddDevice<Mouse>();
            applied = true;
            return this;
        }

        public void Dispose()
        {
            if (!applied) return;
            applied = false;
            InputSystem.RemoveDevice(Keyboard);
            InputSystem.RemoveDevice(Mouse);
            Keyboard = null;
            Mouse = null;
            InputSystem.settings.editorInputBehaviorInPlayMode = focus;
            InputSystem.settings.backgroundBehavior = background;
            InputSystem.settings.updateMode = SavedUpdateMode;
            if (runInBackground) Application.runInBackground = savedRunInBackground;
            if (scriptPhysics) Physics.simulationMode = savedSimulation;
        }
    }
}
