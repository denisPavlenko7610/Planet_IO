using VContainer;
using VContainer.Unity;
using PlanetIO.UI.Loading;

namespace PlanetIO.Bootstrap
{
    public sealed class LoadingLifetimeScope : LifetimeScope
    {
        protected override void Configure(IContainerBuilder builder)
        {
            builder.RegisterComponentInHierarchy<LoadingView>()
                .As<ILoadingView>();

            builder.RegisterEntryPoint<LoadingPresenter>();
        }
    }
}
