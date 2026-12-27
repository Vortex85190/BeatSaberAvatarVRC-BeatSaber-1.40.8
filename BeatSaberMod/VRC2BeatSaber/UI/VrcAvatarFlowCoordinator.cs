using System;
using System.Reflection;
using HMUI;
using Zenject;

namespace VRC2BeatSaber.UI
{
    public class VrcAvatarFlowCoordinator : FlowCoordinator
    {
        private MainFlowCoordinator _mainFlowCoordinator;
        private VrcAvatarMainViewController _mainViewController;

        public void Setup(
            MainFlowCoordinator mainFlowCoordinator,
            VrcAvatarMainViewController mainViewController)
        {
            _mainFlowCoordinator = mainFlowCoordinator;
            _mainViewController = mainViewController;
        }

        protected override void DidActivate(bool firstActivation, bool addedToHierarchy, bool screenSystemEnabling)
        {
            if (firstActivation)
            {
                SetTitle("VRC2BeatSaber");
                showBackButton = true;
                ProvideInitialViewControllers(_mainViewController);
            }
        }

        protected override void BackButtonWasPressed(ViewController topViewController)
        {
            var dismiss = typeof(FlowCoordinator).GetMethod(
                "DismissFlowCoordinator",
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            dismiss?.Invoke(_mainFlowCoordinator, new object[]
            {
                this,
                ViewController.AnimationDirection.Horizontal,
                null,
                false
            });
        }
    }
}
