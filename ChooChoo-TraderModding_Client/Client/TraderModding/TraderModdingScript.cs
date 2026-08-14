using System.Collections.Generic;
using System.Linq;
using System;
using EFT;
using EFT.UI;
using EFT.InventoryLogic;
using UnityEngine;
using TMPro;
using SPT.Reflection.Utils;
using EFT.Trading;
using Diz.LanguageExtensions;
using Diz.Utils;
using EFT.Communications;
using TraderModding.Config;

namespace TraderModding
{
    public class TraderModdingScript : MonoBehaviour
    {
        public EditBuildScreen __instance;
        public IEftSession __session;
        public Item weaponBody = null;

        TraderData traderData;

        public void ToggleTradersOnlyView(bool tradersOnly)
        {
            TraderModdingUtils.ClearBuyAndDetachItems();

            if (tradersOnly && Globals.checkbox_availableOnly_toggle != null && Globals.checkbox_availableOnly_toggle.isOn)
            {
                Globals.checkbox_availableOnly_toggle.SetIsOnWithoutNotify(false);
            }

            UpdateModView();
        }        
        
        public void ToggleOnlyAvailableView(bool onlyAvailable)
        {
            TraderModdingUtils.ClearBuyAndDetachItems();

            if (onlyAvailable && Globals.checkbox_traderOnly_toggle != null && Globals.checkbox_traderOnly_toggle.isOn)
            {
                Globals.checkbox_traderOnly_toggle.SetIsOnWithoutNotify(false);
            }

            UpdateModView();
        }

        bool IsLooseItem(Item item)
        {
            return (item.CurrentAddress is ItemAddress && item.Parent.Container.ParentItem.IsContainer);
        }

        bool IsItemUsable(Item itemToCheck)
        {
            if (itemToCheck == null)
                return false;

            if (__instance.InventoryController.IsItemEquipped(itemToCheck))
                return false;

            if (itemToCheck.IsChildOf(weaponBody))
                return true;

            if (itemToCheck is Weapon)
                return false;

            return IsLooseItem(itemToCheck);
        }

        public void UpdateModView()
        {
            if (__instance == null)
                return;
            
            // Can't get the checkbox for some reason
            if (Globals.checkbox_traderOnly_toggle == null)
                return;
            
            // Get all usable mods on the player and not on any weapon
            Item[] playeritems_usable_mods = { };
            HashSet<MongoID> allmods_player = GetItems_Player(ref playeritems_usable_mods, TraderModdingConfig.ShowAttachedItems.Value);
            
            
            // Array.Sort(playeritems_usable_mods, 
            //     (i2, i1) => String.Compare(i1.LocalizedShortName(), i2.LocalizedShortName(), StringComparison.InvariantCultureIgnoreCase));
            //
            // Remove all items from fake stash to rebuild
            Globals.fakestash.Grid.RemoveAll();
            
            
            // Show only trader items
            if (Globals.checkbox_traderOnly_toggle.isOn)
            {
                foreach (Item item in Globals.allmods)
                {
                    bool traderHasMod = Globals.traderModInfo.ContainsKey(item.TemplateId) && Globals.traderModInfo[item.TemplateId].cost_string[0] != '0';
                    if (!(
                            (TraderModdingConfig.InvertTraderSelection.Value ? !traderHasMod : traderHasMod) ||
                            Globals.itemsOnGun.Contains(item.TemplateId) ||
                            allmods_player.Contains(item.TemplateId)))
                        continue;
                
                    Globals.fakestash.Grid.AddAnywhere(item, EErrorHandlingType.Throw);
                }
            }
            // Show only available items
            else if (Globals.checkbox_availableOnly_toggle.isOn)
            {
                foreach (Item item in Globals.allmods)
                {
                    if (!allmods_player.Contains(item.TemplateId))
                        continue;
                
                    Globals.fakestash.Grid.AddAnywhere(item, EErrorHandlingType.Throw);
                }
            }
            // Show all items
            else
            {
                foreach (Item item in Globals.allmods)
                    Globals.fakestash.Grid.AddAnywhere(item, EErrorHandlingType.Throw);
            }
            

            EditBuildManipulation manip = new EditBuildManipulation(__instance.InventoryController, new CompoundItem[] { (CompoundItem)Globals.fakestashTraderController.RootItem }, playeritems_usable_mods, Globals.profile, __session.RagFair.Available);
            __instance.UpdateManipulation(manip);
            __instance.RefreshWeapon();
        }

        public void GetTraderItems()
        {
            // Get all mods available from traders
            traderData = TraderModdingUtils.GetData(TraderModdingConfig.ShowFleaPriceTags.Value);
            Globals.dollars_to_rubles = traderData.dollar_to_ruble;
            Globals.euros_to_rubles = traderData.euro_to_ruble;

            // I figured for estimating their price, somehow this is 132, no idea about euros, since there are so little items.
            const int bsg_dollars_to_rubles = 132;

            Globals.traderModInfo.Clear();

            foreach (ModInfoData mod in traderData.modInfoData)
            {    
                ModInfo modData = new ModInfo
                {
                    trader_inventory_itemid = mod.id,
                    trader_id = mod.tidx < 0 ? "" : traderData.traderIDs[mod.tidx],
                    cost_string = mod.cost,
                    limit_current = mod.lp,
                    limit_max = mod.lm
                };

                if (!Globals.traderModInfo.ContainsKey(mod.tpl))
                    Globals.traderModInfo.Add(mod.tpl, modData);
                else
                {
                    // Get the current best offer for this mod in the list
                    ModInfo currentMod = Globals.traderModInfo[mod.tpl];
                    
                    // Check for personal limit
                    bool oldLimitReached = currentMod.limit_max != 0 && currentMod.limit_current >= currentMod.limit_max;
                    if (oldLimitReached)
                    {
                        bool newLimitReached = mod.lm != 0 && mod.lp >= mod.lm;
                        // The current entry reached the current personal limit, but the new one doesn't. Replace the available offer with the new one
                        if (!newLimitReached)
                        {
                            Globals.traderModInfo[mod.tpl] = modData;
                            continue;
                        }
                    }
                    
                    // Convert the existing cost to rubles
                    string existingCostString = currentMod.cost_string;
                    int existingCostAmount = 0;
                    try { existingCostAmount = Int32.Parse(existingCostString.Substring(0, existingCostString.Length - 1)); } catch { continue; }

                    int existingCostRubles = 0;
                    char currencyExistingCost = existingCostString.Last<char>();
                    if (currencyExistingCost == 'r')
                        existingCostRubles = existingCostAmount;
                    else if (currencyExistingCost == 'd')
                        existingCostRubles = existingCostAmount * bsg_dollars_to_rubles;
                    else if (currencyExistingCost == 'e')
                        existingCostRubles = existingCostAmount * traderData.euro_to_ruble;


                    // Get the cost for the mod we just tried to add again, then see if lower, if so -> update cost
                    int newCostAmount = 0;
                    try { newCostAmount = Int32.Parse(mod.cost.Substring(0, mod.cost.Length - 1)); } catch { continue; }

                    int newCostRubles = 0;
                    char currencyNewCost = mod.cost.Last<char>();
                    if (currencyNewCost == 'r')
                        newCostRubles = newCostAmount;
                    else if (currencyNewCost == 'd')
                        newCostRubles = newCostAmount * bsg_dollars_to_rubles;
                    else if (currencyNewCost == 'e')
                        newCostRubles = newCostAmount * traderData.euro_to_ruble;


                    if (newCostRubles < existingCostRubles)         
                        Globals.traderModInfo[mod.tpl] = modData;
                }
            }
        }

        HashSet<MongoID> GetItems_Player(ref Item[] playeritems_usable_mods, bool showAttachedItems)
        {
            if (showAttachedItems)
                playeritems_usable_mods = __instance.InventoryController.Inventory.GetPlayerItems(EPlayerItems.AllExceptHideoutStashes).ToArray<Item>();
            else
                playeritems_usable_mods = __instance.InventoryController.Inventory.GetPlayerItems(EPlayerItems.AllExceptHideoutStashes).Where(IsItemUsable).ToArray<Item>();
            
            return new HashSet<MongoID>(playeritems_usable_mods.Select(mod => mod.TemplateId));
        }

        public void GetItemsInUse()
        {
            var allPlayerItems = __instance.InventoryController.Inventory.GetPlayerItems(EPlayerItems.AllExceptHideoutStashes);
            
            // Get all usable items, could be way more efficient than this linq spaghetti, but meh.
            Globals.itemsAvailable = new HashSet<MongoID>(allPlayerItems.Where(IsItemUsable).Select(mod => mod.TemplateId));
            Globals.itemsInUse_realItem = allPlayerItems.Where(item => !Globals.itemsAvailable.Contains(item.TemplateId)).ToList();
            Globals.itemsInUseTemplates = Globals.itemsInUse_realItem.Select(mod => mod.TemplateId).ToArray();
            Globals.itemsInUseNonBuyable = Globals.itemsInUseTemplates.Where(item => !traderData.modInfoData.Any(mod => mod.tpl == item)).ToArray();
            
        }

        public void GetItemsOnGun()
        {
            if (weaponBody == null) { ConsoleScreen.LogError("Couldn't get items on gun, weaponBody == null"); return; }

            // Get all mods that are already on the gun we are modding
            Globals.itemsOnGun = weaponBody.GetAllItems().OfType<Mod>().Select(mod => mod.TemplateId).ToArray();
        }

        public void UpdateBuildCostPanel()
        {
            if (Globals.buildCostPanelGO != null)
            {
                Globals.buildCostPanelGO.SetActive(TraderModdingConfig.ShowBuildCost.Value);
            }

            if (Globals.buildCostTextGO != null)
            {
                var panelText = Globals.buildCostTextGO.GetComponent<TextMeshProUGUI>();
                panelText.fontSize = TraderModdingConfig.BuildCostFontSize.Value;
            }
        }

        public void RefreshEverything(bool getTraderData = true)
        {
            GetItemsOnGun();

            if (getTraderData)
            {
                // Get the trader items
                GetTraderItems();
            }

            // Get items in use
            GetItemsInUse();
            
            UpdateModView();

            UpdateBuildCostPanel();
        }

        /// <summary>On-screen message, mirrored to BepInEx/LogOutput.log.</summary>
        private static void Say(string message)
        {
            NotificationManager.DisplayMessageNotification(message, ENotificationDurationType.Long);
            TraderModdingPlugin.Log?.LogInfo(message);
        }

        /// <summary>On-screen warning, mirrored to BepInEx/LogOutput.log.</summary>
        private static void Warn(string message)
        {
            NotificationManager.DisplayWarningNotification(message, ENotificationDurationType.Long);
            TraderModdingPlugin.Log?.LogWarning(message);
        }

        /// <summary>Log only - detail worth having after the fact but too noisy for the screen.</summary>
        private static void Detail(string message)
        {
            TraderModdingPlugin.Log?.LogInfo(message);
        }

        /// <summary>Readable currency name, so a price in the log is never ambiguous.</summary>
        private static string CurrencyName(MongoID templateId)
        {
            switch (templateId.ToString())
            {
                case "5449016a4bdc2d6f028b456f": return "RUB";
                case "5696686a4bdc2da3298b456a": return "USD";
                case "569668774bdc2da2298b4568": return "EUR";
                default: return templateId.ToString();
            }
        }

        public async void TryToBuyItems()
        {
            if (Globals.itemsToBuy.Count == 0)
                return;

            Detail("QUICK BUY: " + Globals.itemsToBuy.Count + " item(s) queued, flea buying "
                   + (TraderModdingConfig.QuickBuyFleaItems.Value
                        ? (TraderModdingConfig.QuickBuyFleaDryRun.Value ? "on (DRY RUN)" : "on (LIVE - will spend money)")
                        : "off"));

            ITradingSession traderInteractions = ClientAppUtils.GetMainApp().Session;

            Dictionary<char, MongoID> map_currency = new Dictionary<char, MongoID>()
            {
                { 'r',  "5449016a4bdc2d6f028b456f" },
                { 'd',  "5696686a4bdc2da3298b456a" },
                { 'e',  "569668774bdc2da2298b4568" }
            };

            // Get the trader for each item
            foreach (var itemToBuyMongoID in Globals.itemsToBuy)
            {
                ModInfo modInfo = Globals.traderModInfo[itemToBuyMongoID];
                // No trader carries this one, so it has to come off the flea.
                if (modInfo.trader_id == "")
                {
                    if (!TraderModdingConfig.QuickBuyFleaItems.Value)
                    {
                        Warn("Skipping flea item: " + itemToBuyMongoID.LocalizedShortName());
                        continue;
                    }

                    await TryBuyFleaItem(itemToBuyMongoID);
                    continue;
                }
                
                // Check if limit reached
                if (modInfo.limit_max > 0 && modInfo.limit_current >= modInfo.limit_max)
                {
                    Warn(itemToBuyMongoID.LocalizedShortName() + " limit reached (" + modInfo.limit_current + "/" + modInfo.limit_max + ")");
                    continue;
                }

                // Get the cost of the item from the cost string
                int cost_amount = 0;
                try { cost_amount = Int32.Parse(modInfo.cost_string.Substring(0, modInfo.cost_string.Length - 1)); }
                catch { continue; }

                // Get the money to pay with. Stash only, nothing locked - see GetSpendableMoney.
                var money_stacks = GetSpendableMoney(map_currency[modInfo.cost_string.Last()]);
                // If there is no stack of that currency, or not enough, you broke :)
                if (money_stacks.Count == 0 || money_stacks.Sum(item => item.StackObjectsCount) < cost_amount)
                {
                    Warn("Not enough money for: " + itemToBuyMongoID.LocalizedShortName());
                    continue;
                }

                // Reference the money stacks (The backend seems to look for other stacks, so the first index is enough)
                TradingItemReference[] refs = { new EFT.Trading.TradingItemReference { Item = money_stacks[0], Count = cost_amount } };

                // Purchase from the selected trader with inventory item id, and the money references
                var buyItemTask = traderInteractions.ConfirmPurchase(modInfo.trader_id, modInfo.trader_inventory_itemid, 1, 0, refs);
                if (!buyItemTask.IsCompleted)
                    await buyItemTask;

                if (buyItemTask.Result.Succeed)
                {
                    // Count up the purchased limit, because server refresh comes later, track this offline to prevent purchasing multiple items if the stock limit is reached
                    Globals.traderModInfo[itemToBuyMongoID].limit_current++;
                    string costText = modInfo.cost_string;
                    TraderModdingUtils.TransformPriceTextToColored(ref costText);
                    Say("Bought " + itemToBuyMongoID.LocalizedShortName() + " for " + costText);
                }
            }


            TraderModdingUtils.ClearBuyAndDetachItems();

            // Don't know why I can't make the Assemble button see the changes in inventory without doing this...
            __instance.CreateBuildManipulation();

            RefreshEverything(true);
        }

        /// <summary>
        /// The money the game itself treats as spendable: the stash, minus anything locked.
        ///
        /// GetAllItemByTemplate looks like the obvious call and is what this mod used to reach for,
        /// but it runs through GetPlayerItems(EPlayerItems.All) - the stash *plus equipment*, which
        /// means the rig, the pockets and the secure container. It would spend the roubles being
        /// held back for the next raid without ever mentioning it. The game's own
        /// HandoverRagfairMoneyWindow reads Stash.GetAllItemsFromCollection() and skips
        /// EItemPinLockState.Locked, so match that exactly.
        ///
        /// Pinned money stays spendable on purpose: the handover window only excludes Locked, and
        /// this should not be stricter than the window it stands in for.
        /// </summary>
        private List<Item> GetSpendableMoney(MongoID currencyTpl)
        {
            Inventory inventory = __instance.InventoryController.Inventory;
            if (inventory == null || inventory.Stash == null)
                return new List<Item>();

            return inventory.Stash.GetAllItemsFromCollection()
                .Where(item => item != null
                            && item.TemplateId == currencyTpl
                            && item.PinLockState != EItemPinLockState.Locked)
                .ToList();
        }

        /// <summary>
        /// Buy one mod off the flea market, for the mods no trader carries. Only ever takes cash
        /// offers: a barter offer would spend items out of the stash, which is far harder to undo
        /// than roubles.
        /// </summary>
        private async System.Threading.Tasks.Task TryBuyFleaItem(MongoID tpl)
        {
            string itemName = tpl.LocalizedShortName();

            EFT.UI.Ragfair.RagFair ragfair = __session.RagFair;
            if (ragfair == null || !ragfair.Available)
            {
                Warn("Flea market unavailable, skipping " + itemName);
                return;
            }

            // Player offers only. Searching any owner type pulls in the flea's *trader* offers,
            // and those are the very stock a loyalty level was blocking - anything that reaches
            // this method is by definition not buyable from its trader, so its trader offers are
            // locked too and every purchase of one fails. Buying from players is the fallback.
            //
            // Ask the session directly rather than going through RagFair.GetOffers. That one keys
            // its cache on the screen's *current* filter rule rather than the one passed in, so it
            // hands back the build screen's offers and never runs our search; it also returns a
            // default success while another fetch is in flight, and clears the shared offer list
            // the flea UI is bound to. The backend takes the template as handbookId - there is no
            // filterSearchId on this call, which is why setting that on the rule did nothing.
            var offersResult = await __session.GetOffers(
                0,                                      // page
                15,                                     // limit
                (int)EFT.UI.Ragfair.ESortType.Price,    // sort by price
                false,                                  // direction: false is cheapest-first. Named
                                                        // "direction", not "ascending" - SortOffers
                                                        // does ThenBy(RequirementsCost) when it is
                                                        // false, and the flea's own default rule
                                                        // pairs it with Price for its default view.
                                                        // Matters: this limit of 15 has to be the
                                                        // cheapest 15, not the dearest.
                0,                                      // any currency
                0, 0,                                   // price from / to
                0, 0,                                   // quantity from / to
                0, 100,                                 // condition from / to
                false,                                  // one hour expiration
                true,                                   // removeBartering - cash offers only
                (int)EFT.UI.Ragfair.EOfferOwnerType.PlayerOwnerType,  // see note below
                true,                                   // onlyFunctional
                tpl.ToString(),                         // handbookId - the template we want
                string.Empty,                           // linkedSearchId
                string.Empty,                           // neededSearchId
                new Dictionary<string, int>(),          // buildItems
                0,                                      // buildCount
                false);                                 // updateOfferCount

            if (offersResult.Failed || offersResult.Value.offers == null)
            {
                Warn("Flea search failed for " + itemName);
                return;
            }

            EFT.UI.Ragfair.Offer[] returnedOffers = offersResult.Value.offers;
            Detail("  flea search " + itemName + " (" + tpl + "): " + returnedOffers.Length + " offer(s) returned");

            EFT.UI.Ragfair.Offer offer = returnedOffers
                .Where(o => o != null && o.Item != null && o.Item.TemplateId == tpl)
                // Belt and braces on the owner-type filter above: a trader offer here is
                // loyalty-locked and will always fail at purchase.
                .Where(o => o.MemberType != EMemberCategory.Trader)
                .Where(o => o.OnlyMoney && o.CanBeBought && !o.Locked && !o.NotAvailable && !o.Expired && !o.LimitsReached)
                .OrderBy(o => o.SummaryCost)
                .FirstOrDefault();

            if (offer == null)
            {
                // Report the raw count too - "none returned" and "returned but all rejected" are
                // very different problems and otherwise look identical from in game.
                Warn("No cash offer found for " + itemName + " (" + returnedOffers.Length + " returned)");
                return;
            }

            // Take the price from the offer's own requirement. SummaryCost is normalised to
            // roubles, so on a dollar or euro offer it is the wrong number in the wrong currency -
            // it made an affordable barrel look unaffordable by comparing roubles against dollars.
            var requirement = offer.Requirements.FirstOrDefault(r => r != null && !string.IsNullOrEmpty(r.TemplateId));
            if (requirement == null)
            {
                Warn("Could not read the price of " + itemName);
                return;
            }

            MongoID currencyTpl = requirement.TemplateId;
            int cost = requirement.IntCount;
            if (cost <= 0)
            {
                Warn("Nonsensical price on offer for " + itemName);
                return;
            }

            var money_stacks = GetSpendableMoney(currencyTpl);
            if (money_stacks.Count == 0 || money_stacks.Sum(item => item.StackObjectsCount) < cost)
            {
                Warn("Not enough money for: " + itemName);
                return;
            }

            // The flea wants ItemReferences (money identified by id), not the TradingItemReference
            // stack-and-count structs the trader path passes to ConfirmPurchase.
            //
            // ExistingCount is the amount actually handed over - this is how the game's own
            // HandoverRagfairMoneyWindow builds it, and it does not set RequiredCount at all.
            // Passing the whole stack size here spends the whole stack: that is what cost 1,008,763
            // roubles for a 63,913 rouble magazine. Take from as many stacks as the price needs.
            List<ItemReference> moneyRefs = new List<ItemReference>();
            int remaining = cost;
            foreach (var stack in money_stacks)
            {
                if (remaining <= 0)
                    break;

                int take = Math.Min(stack.StackObjectsCount, remaining);
                moneyRefs.Add(new ItemReference
                {
                    Id = stack.Id.ToString(),
                    TemplateId = stack.TemplateId.ToString(),
                    ExistingCount = take
                });
                remaining -= take;
            }

            if (remaining > 0)
            {
                Warn("Not enough money for: " + itemName);
                return;
            }

            // Log the handover in full. An overcharge is invisible in the on-screen message, which
            // only ever showed the asking price - this is the line that shows what is really paid.
            Detail("  paying " + cost + " x " + requirement.TemplateId + " for " + itemName
                   + " (offer " + offer.Id + ", seller " + (offer.User != null ? offer.User.Nickname : "?")
                   + ", SummaryCost " + offer.SummaryCost + ")");
            foreach (var r in moneyRefs)
                Detail("    handing over " + r.ExistingCount + " from stack " + r.Id);

            // Checked last, deliberately: everything above is a rehearsal of the real purchase, so
            // the dry run logs the actual handover rather than just the asking price. The whole
            // point is to be able to see an overcharge before it happens.
            if (TraderModdingConfig.QuickBuyFleaDryRun.Value)
            {
                Say("[DRY RUN] Would buy " + itemName + " off the flea for "
                    + cost + " " + CurrencyName(currencyTpl)
                    + " (total handed over: " + moneyRefs.Sum(r => r.ExistingCount) + ")");
                return;
            }

            CommoditiesToPurchase purchases = new CommoditiesToPurchase();
            purchases.Add(new CommodityToPurchase(offer, 1, moneyRefs));

            var buyTask = ragfair.Purchase(purchases);
            if (!buyTask.IsCompleted)
                await buyTask;

            if (buyTask.Result.Succeed)
                Say("Bought " + itemName + " off the flea for " + cost + " " + CurrencyName(currencyTpl));
            else
                Warn("Flea purchase failed for " + itemName);
        }

        public async void TryToDetachInUseItems()
        {
            // Nothing to detach.
            if (Globals.itemsToDetach.Count == 0)
                return;

            // Go through all the template IDs we would like to detach
            foreach (string tplID in Globals.itemsToDetach)
            {
                List<Item> listEquipped = new List<Item>();
                List<Item> listOnWeapons = new List<Item>();
                List<Item> listOnAnything = new List<Item>();
                Dictionary<MongoID, string> parentWeaponDict  = new Dictionary<MongoID, string>();

                // Find all possible items that we could detach for the given template id
                var allDetachPossibilities = Globals.itemsInUse_realItem.Where(item => item.TemplateId == tplID).ToList();
                foreach (var item in allDetachPossibilities)
                {
                    // Go through the parent hierarchy to find out if it is equipped, attached to weapons, or to something else
                    var parents = item.GetAllParentItems(true);
                    bool addedAsEquippedOrWeapon = false;
                    string weaponName = "";
                    
                    foreach (var parent in parents)
                    {
                        if (parent is Weapon)
                        {
                            if (__instance.InventoryController.IsItemEquipped(parent))
                            {
                                listEquipped.Add(item);
                            }
                            else
                            {
                                listOnWeapons.Add(item);
                            }
                            addedAsEquippedOrWeapon = true;
                            weaponName = parent.ShortName.Localized();
                            break;
                        }
                    }
                    if (!addedAsEquippedOrWeapon)
                    {
                        listOnAnything.Add(item);
                    }

                    // Track if / which weapon is the top level parent
                    parentWeaponDict[item.Id] = weaponName;
                }

                Item bestCandidateToDetach = null;
                bool bestCandidateIsEquipped = false;
                // First get an item that is attached to anything, mounts etc.
                if (listOnAnything.Count > 0)
                {
                    bestCandidateToDetach = listOnAnything[0];
                }
                // If there are none, remove from existing weapons
                else if (listOnWeapons.Count > 0)
                {
                    bestCandidateToDetach = listOnWeapons[0];
                }
                // Otherwise we won't detach it.
                else
                {
                    bestCandidateToDetach = listEquipped[0];
                    bestCandidateIsEquipped = true;
                }

             
                if (bestCandidateToDetach != null)
                {
                    string moveItemName = bestCandidateToDetach.ShortName.Localized();
                    string parentName = bestCandidateToDetach.Parent.Container.ParentItem.ShortName.Localized();
                    
                    if (!bestCandidateIsEquipped || TraderModdingConfig.DetachEquippedItems.Value)
                    {
                        // Try to move the item to stash
                        bool moveSuccess = false;
                        OperationResult<IItemOperationResult> moveOperationSimulation = ItemManipulator.QuickFindAppropriatePlace(bestCandidateToDetach, __instance.InventoryController, __instance.InventoryController.Inventory.Stash.ToEnumerable<Stash>(), ItemManipulator.EMoveItemOrder.TryTransfer, true);
                        if (moveOperationSimulation.Succeeded)
                        {
                            var moveItemTask = __instance.InventoryController.TryRunNetworkTransaction(moveOperationSimulation, null);
                            if (!moveItemTask.IsCompleted)
                            {
                                await moveItemTask;
                            }
                            moveSuccess = moveItemTask.Result.Succeed;
                        }
                        
                        // Modify the parent string to indicate if the toplevel parent was a weapon
                        string weaponString = parentWeaponDict[bestCandidateToDetach.Id];
                        if (!weaponString.IsNullOrEmpty())
                        {
                            if (parentName != weaponString)
                                parentName += " (" + weaponString + ")";
                        }

                        string detachText = TraderModdingUtils.ColorText(moveItemName, "c4bc89") + " from " +
                                            TraderModdingUtils.ColorText(parentName, "c4bc89");
                        if (moveSuccess)
                            Say("Detached " + detachText);
                        else
                            Warn("Detaching of " + detachText + " failed!");
                    }
                    else
                    {
                        Warn("Did not detach " + moveItemName + ", because it is equipped!");
                    }
                }
                else
                {
                    Warn("Could not find any appropriate item to detach!");
                }
            }

            TraderModdingUtils.ClearBuyAndDetachItems();

            // Don't know why I can't make the Assemble button see the changes in inventory without doing this...
            __instance.CreateBuildManipulation();

            // Overwrite the above manipulation with our own again, and update item states, at least dont get trader data again
            RefreshEverything(false);
        }
    }
}
