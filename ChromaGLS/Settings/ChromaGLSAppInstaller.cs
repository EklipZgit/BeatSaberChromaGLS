using ChromaGLS.Updates;
using JetBrains.Annotations;
using Zenject;

namespace ChromaGLS.Settings
{
    [UsedImplicitly]
    internal class ChromaGLSAppInstaller : Installer
    {
        private readonly Config _config;
        private readonly StartupUpdateCheck _updateCheck;
        private readonly PluginUpdateInstaller _updateInstaller;

        private ChromaGLSAppInstaller(Config config, StartupUpdateCheck updateCheck, PluginUpdateInstaller updateInstaller)
        {
            _config = config;
            _updateCheck = updateCheck;
            _updateInstaller = updateInstaller;
        }

        public override void InstallBindings()
        {
            // Bind the BSIPA-generated config into the app container so ChromaGLSSettingsUI can resolve it in the menu container.
            Container.BindInstance(_config);
            Container.BindInstance(_updateCheck);
            Container.BindInstance(_updateInstaller);
            Container.BindInterfacesAndSelfTo<FerrofluidReflectionPackService>().AsSingle().NonLazy();
#if FERROFLUID_TWEAKS
            Container.Bind<FpfcFrameTimingOverlay>().FromNewComponentOnNewGameObject().AsSingle().NonLazy();
#endif
        }
    }
}
