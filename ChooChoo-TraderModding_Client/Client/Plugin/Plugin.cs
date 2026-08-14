using BepInEx;
using TraderModding.Config;

namespace TraderModding
{
	[BepInPlugin("com.choochoo.tradermodding", "Choo² Trader Modding", "2.1.2")]
	public class TraderModdingPlugin : BaseUnityPlugin
	{
		/// <summary>
		/// Everything the mod shows on screen also goes here, so a buy trip can be read back out of
		/// BepInEx/LogOutput.log instead of off a screenshot.
		/// </summary>
		internal static BepInEx.Logging.ManualLogSource Log;

		private void Awake()
		{
			Log = Logger;

			TraderModdingConfig.InitConfig(Config);

            new EditBuildScreenPatch().Enable();
			new EditBuildScreenShowPatch().Enable();
			new EditBuildScreenClosePatch().Enable();
			new EditBuildScreenAssembledWeaponPatch().Enable();
			new DropDownPatch().Enable();
			new DropDownPatchDeleteOverlays().Enable();
			new ModdingScreenSlotViewPatch().Enable();
			new WeaponUpdatePatch().Enable();

			// After spawning all icons, refresh build cost
			new ItemObserveScreenRefreshIconsPatch().Enable();

			// Zoom in / out
			new ItemObserveScreenPatch().Enable();   
        }
	}
}
