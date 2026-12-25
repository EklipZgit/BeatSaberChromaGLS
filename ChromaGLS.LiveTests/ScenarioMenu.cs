using System;
using System.Collections;
using System.IO;
using BeatSaberMarkupLanguage;
using BeatSaberMarkupLanguage.Attributes;
using BeatSaberMarkupLanguage.MenuButtons;
using BeatSaberMarkupLanguage.Util;
using HMUI;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace ChromaGLS.LiveTests
{
    internal sealed class ScenarioMenu : IDisposable
    {
        private readonly LiveSuite suite;
        private readonly MenuButton button;
        private MenuButtons registration;
        private ScenarioFlow flow;

        internal ScenarioMenu(LiveSuite suite)
        {
            this.suite = suite;
            button = new MenuButton("Ferrofluid scenarios", "Replay a live cube physics scenario", Open);
            MainMenuAwaiter.MainMenuInitializing += Register;
            if (MainMenuAwaiter.WaitForMainMenuAsync().IsCompleted)
                Register();
        }

        private void Register()
        {
            registration = MenuButtons.Instance;
            registration.RegisterButton(button);
        }

        private void Open()
        {
            FlowCoordinator parent = ReadyParent();
            if (parent == null)
                return;
            if (flow == null)
            {
                flow = BeatSaberUI.CreateFlowCoordinator<ScenarioFlow>();
                flow.Suite = suite;
            }
            flow.Parent = parent;
            flow.Parent.PresentFlowCoordinator(flow);
        }

        private static FlowCoordinator ReadyParent()
        {
            MainFlowCoordinator main = BeatSaberUI.MainFlowCoordinator;
            FlowCoordinator parent = main.YoungestChildFlowCoordinatorOrSelf();
            return parent.isActivated && !parent.isInTransition && parent.topViewController != null ? parent : null;
        }

        internal IEnumerator Smoke(string output)
        {
            while (registration == null || Settings.FerrofluidPhysicsWorld.Active == null || ReadyParent() == null)
                yield return null;

            button.ButtonClicked();
            while (!flow.Ready)
                yield return null;

            flow.Output = output;
            flow.PressTilt9();
            File.WriteAllText(Path.Combine(output, "menu-smoke.txt"), "Opened the mod-menu panel and invoked its bound 9° button.");
        }

        public void Dispose()
        {
            MainMenuAwaiter.MainMenuInitializing -= Register;
            registration?.UnregisterButton(button);
            if (flow != null)
                Object.Destroy(flow.gameObject);
        }
    }

    public sealed class ScenarioFlow : FlowCoordinator
    {
        private ScenarioView view;
        internal LiveSuite Suite { get; set; }
        internal FlowCoordinator Parent { get; set; }
        internal string Output { get; set; }
        internal bool Ready => view != null && view.Ready;
        internal void PressTilt9() => view.PressTilt9();

        protected override void DidActivate(bool firstActivation, bool addedToHierarchy, bool screenSystemEnabling)
        {
            if (!firstActivation)
                return;
            SetTitle("Ferrofluid scenarios");
            showBackButton = true;
            view = BeatSaberUI.CreateViewController<ScenarioView>();
            view.Flow = this;
            ProvideInitialViewControllers(view);
        }

        protected override void BackButtonWasPressed(ViewController topViewController) => Close();

        internal void Run(Scenario scenario)
        {
            if (Suite.Queue(scenario, Output))
                Close();
        }

        private void Close() => Parent.DismissFlowCoordinator(this);

        private void OnDestroy()
        {
            if (view != null)
                Object.Destroy(view.gameObject);
        }
    }

    public sealed class ScenarioView : ViewController
    {
        internal ScenarioFlow Flow { get; set; }
        [UIComponent("tilt-9-button")] private readonly Button tilt9 = null;
        internal bool Ready => tilt9 != null;
        internal void PressTilt9() => tilt9.onClick.Invoke();

        protected override void DidActivate(bool firstActivation, bool addedToHierarchy, bool screenSystemEnabling)
        {
            if (!firstActivation)
                return;

            BSMLParser.Instance.Parse(@"
<vertical spacing='4' preferred-width='100'>
  <horizontal spacing='4'>
    <button text='Centered drop' on-click='centered' preferred-width='47'/>
    <button text='Off-corner drop' on-click='off-corner' preferred-width='47'/>
  </horizontal>
  <horizontal spacing='4'>
    <button text='3° tilt drop' on-click='tilt-3' preferred-width='47'/>
    <button id='tilt-9-button' text='9° tilt drop' on-click='tilt-9' preferred-width='47'/>
  </horizontal>
  <horizontal spacing='4'>
    <button text='Held slow sweep' on-click='held-slow' preferred-width='47'/>
    <button text='Held fast sweep' on-click='held-fast' preferred-width='47'/>
  </horizontal>
  <horizontal spacing='4'>
    <button text='Floor slide' on-click='floor' preferred-width='47'/>
    <button text='Wall slide' on-click='wall' preferred-width='47'/>
  </horizontal>
  <horizontal spacing='4'>
    <button text='Grab reposition' on-click='grab-reposition' preferred-width='47'/>
    <button text='Fast throw' on-click='fast-throw' preferred-width='47'/>
  </horizontal>
  <horizontal spacing='4'>
    <button text='Grip recovery' on-click='grip-recovery' preferred-width='47'/>
    <button text='Held sweep contact' on-click='held-sweep-contact' preferred-width='47'/>
  </horizontal>
  <button text='Corner grip comparison' on-click='grip' preferred-width='55'/>
</vertical>", gameObject, this);
        }

        [UIAction("centered")] private void Centered() => Flow.Run(Scenario.CenteredDrop);
        [UIAction("off-corner")] private void OffCorner() => Flow.Run(Scenario.OffCornerDrop);
        [UIAction("tilt-3")] private void Tilt3() => Flow.Run(Scenario.Tilted3);
        [UIAction("tilt-9")] private void Tilt9() => Flow.Run(Scenario.Tilted9);
        [UIAction("held-slow")] private void HeldSlow() => Flow.Run(Scenario.HeldSlow);
        [UIAction("held-fast")] private void HeldFast() => Flow.Run(Scenario.HeldFast);
        [UIAction("floor")] private void Floor() => Flow.Run(Scenario.FloorRoll);
        [UIAction("wall")] private void Wall() => Flow.Run(Scenario.WallRoll);
        [UIAction("grab-reposition")] private void GrabReposition() => Flow.Run(Scenario.GrabReposition);
        [UIAction("fast-throw")] private void FastThrow() => Flow.Run(Scenario.FastThrow);
        [UIAction("grip-recovery")] private void GripRecovery() => Flow.Run(Scenario.GripRecovery);
        [UIAction("held-sweep-contact")] private void HeldSweepContact() => Flow.Run(Scenario.HeldSweepContact);
        [UIAction("grip")] private void Grip() => Flow.Run(Scenario.CornerGrip);
    }
}
