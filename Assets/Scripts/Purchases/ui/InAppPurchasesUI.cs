using Fulbo;
using Fulbo.DB;
using Fulbo.UI;
using System.Collections.Generic;
using UnityEngine;

namespace Purchasing.UI
{
    /// <summary>
    /// Panel del shop para packs de galaxium (HARD_PACKS, compra in-app real)
    /// o de monedas (SOFT_PACKS, se canjean con galaxium en el servidor).
    /// </summary>
    public class InAppPurchasesUI : Fulbo.UI.Shop.ShopPanel
    {
        List<int> hardPacks = new List<int>();
        [SerializeField] InAppPurchaseCoinButtonUI[] buttons;
        int id;
        bool busy;

        void Awake()
        {
            BuyingConsumables.OnPricesReady += RefreshPrices;
            PricesData.OnPricesLoaded += RefreshPrices;
        }
        void OnDestroy()
        {
            BuyingConsumables.OnPricesReady -= RefreshPrices;
            PricesData.OnPricesLoaded -= RefreshPrices;
        }

        public void Init()
        {
            int _id = 1;
            foreach (InAppPurchaseCoinButtonUI b in buttons)
            {
                if (b == null) continue;
                b.Init(_id, OnClicked);
                _id++;
            }
            if (type == Fulbo.UI.Shop.Shop.sectionType.HARD_PACKS)
                Data.Instance.buyingConsumables.Init();
            RefreshPrices();
        }

        void RefreshPrices()
        {
            PricesData pd = Data.Instance.pricesData;
            if (pd == null || pd.jsonNode == null) return;

            if (type == Fulbo.UI.Shop.Shop.sectionType.SOFT_PACKS)
            {
                List<PricesData.SoftData> arr = pd.GetPricesSoft();
                string t = Data.Instance.texts.Get("coins");
                for (int i = 0; i < buttons.Length && i < arr.Count; i++)
                    if (buttons[i] != null) buttons[i].InitData(arr[i].soft, t, arr[i].hard);
            }
            else if (type == Fulbo.UI.Shop.Shop.sectionType.HARD_PACKS)
            {
                hardPacks = pd.GetPricesHard();
                List<string> prices = Data.Instance.buyingConsumables.GetPrices();
                string t = Data.Instance.texts.Get("fulbo");
                for (int i = 0; i < buttons.Length; i++)
                {
                    if (buttons[i] == null) continue;
                    string price = i < prices.Count ? prices[i] : "";
                    int amount = i < hardPacks.Count ? hardPacks[i] : 0;
                    buttons[i].InitData(amount, t, price);
                }
            }
        }

        void OnClicked(int id)
        {
            if (id == 0 || busy) return;
            this.id = id;
            if (type == Fulbo.UI.Shop.Shop.sectionType.SOFT_PACKS)
                BuySoftCurrency(id);
            else
            {
                busy = true;
                Data.Instance.buyingConsumables.BuyHardCurrency(id, OnHardDone);
            }
        }

        void OnHardDone(bool isOk)
        {
            busy = false;
            if (!isOk) return;

            Dictionary<string, object> param = new Dictionary<string, object>();
            param.Add("product", id);
            Events.OnTrack("PurchaseDone", param);

            int totalParticles = id - 1 < hardPacks.Count ? hardPacks[id - 1] : 20;
            if (id == 5) totalParticles = 21; // la más grosa de las partículas
            else if (totalParticles > 20) totalParticles = 20;
            Vector3 pos = buttons[id - 1].transform.position;
            float plus = buttons[id - 1].value;
            float from = DBManager.Instance.DbUserData.data.hard_currency;
            Events.OnFlyingParticles(totalParticles, FlyingParticlesUI.types.HARD, pos, from, plus);
        }

        void BuySoftCurrency(int id)
        {
            if (DBManager.Instance.DbUserData.data.hard_currency < buttons[id - 1].price)
            {
                Events.PopupText(Data.Instance.texts.Get("not_enough_hard"), Data.Instance.texts.Get("not_enough_hardText"), null);
                return;
            }
            busy = true;
            Dictionary<string, object> param = new Dictionary<string, object>();
            param.Add("product", id);
            Events.OnTrack("BuySoftCurrency", param);
            Events.OnLoadingPanel(true);
            DBManager.Instance.DbCoins.BuySoft(id, BuySoftReady);
        }

        void BuySoftReady(bool isOk, string feedback)
        {
            busy = false;
            Events.OnLoadingPanel(false);
            if (!isOk) return;

            Vector3 pos = buttons[id - 1].transform.position;
            float from = DBManager.Instance.DbUserData.data.score;
            float plus = buttons[id - 1].value;
            Events.OnFlyingParticles(20, FlyingParticlesUI.types.COINS, pos, from, plus);
            DBEvents.LoadUserData(OnUserLoaded);
        }

        void OnUserLoaded()
        {
            Events.OnBuyReady();
            Events.RefreshHardCurrency(DBManager.Instance.DbUserData.data.hard_currency);
            Events.RefreshScore(DBManager.Instance.DbUserData.data.score);
        }
    }
}
