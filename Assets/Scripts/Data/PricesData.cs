using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
//using UnityEngine.Purchasing.MiniJSON;

namespace Fulbo
{
    public class PricesData : MonoBehaviour
    {
        // Antes en S3 / API Gateway; ahora los sirve la Cloud Function (ver db/functions/src/data/economy.json)
        string url_dev { get { return DB.DBManager.Instance.URL + "rewards_and_prices"; } }
        string url_prod { get { return DB.DBManager.Instance.URL + "rewards_and_prices"; } }
        string playerPacks_url { get { return DB.DBManager.Instance.URL + "playersPacks"; } }

        public SimpleJSON.JSONNode jsonNode;

        public SimpleJSON.JSONNode playerPacksJson;
        /// Se dispara cuando llegan los precios de los packs de jugadores.
        public static Action OnPlayerPacksLoaded = delegate { };
        /// Se dispara cuando llegan rewards_and_prices.
        public static Action OnPricesLoaded = delegate { };

        string today;

        public class TierData
        {
            public float win;
            public float bonus;
        }
        public class SoftData
        {
            public int hard;
            public int soft;
        }
        public class PlayersPackData
        {
            public List<QtySoftHard> pack1;
            public List<QtySoftHard> pack2;
            public List<QtySoftHard> pack3;
            public List<QtySoftHard> pack4;
        }
        public class QtySoftHard
        {
            public int hard;
            public int hardRegular;
            public int hardOnSalePercentage;
            public int soft;
            public int qty;
        }
        private void Start()
        {
            if (Data.Instance.mode == Data.modes.PARTYMODE) return;
            LoadData(null);
            StartCoroutine(GetPlayerPacksPrices());
        }
        public void LoadData(Action OnReady)
        {
            StartCoroutine(GetData(OnReady));
        }
        IEnumerator GetData(System.Action OnReady)
        {
            string url = url_dev;

            if (DB.DBManager.Instance.versionMode == DB.DBManager.versionModes.PROD) url = url_prod;

            using (WWW www = new WWW(url))
            {
                yield return www;
                if (www.error != null)
                {
                    Events.OnPopup("Connection error. Lets try again...", null);
                    yield return new WaitForSeconds(3);
                    LoadData(OnReady);
                }
                else
                {
                    SetData(www.text);
                    OnPricesLoaded();
                    if(OnReady != null) OnReady();
                }
            }
        }

        public void SetData(string jsonString) {
            jsonNode = SimpleJSON.JSON.Parse(jsonString);
        }

        bool loadingPlayerPacks;
        IEnumerator GetPlayerPacksPrices() {
            if (loadingPlayerPacks) yield break; // ya hay un pedido en curso
            loadingPlayerPacks = true;
            using (WWW www = new WWW(playerPacks_url)) {
                yield return www;
                if (www.error != null) {
                    Events.OnPopup("Connection error. Lets try again...", null);
                    yield return new WaitForSeconds(3);
                    loadingPlayerPacks = false;
                    StartCoroutine(GetPlayerPacksPrices());
                } else {
                    loadingPlayerPacks = false;
                    playerPacksJson = SimpleJSON.JSON.Parse(www.text);
                    today = Utils.Today(DB.DBManager.Instance.versionMode == DB.DBManager.versionModes.PROD);
                    OnPlayerPacksLoaded();
                }
            }
        }

        /// En Start se saltean si el modo todavía era PARTYMODE (antes del login): se piden al necesitarlos.
        public void EnsureLoaded()
        {
            if (jsonNode == null) LoadData(null);
            if (playerPacksJson == null) StartCoroutine(GetPlayerPacksPrices());
        }

        public SimpleJSON.JSONNode GetPlayerPacks(string packKey, string qKey) {
            if (playerPacksJson == null || Utils.Today(DB.DBManager.Instance.versionMode == DB.DBManager.versionModes.PROD) != today)
                StartCoroutine(GetPlayerPacksPrices()); // refresca precios (ofertas del día)
            if (playerPacksJson == null) return null;
            return playerPacksJson[packKey][qKey];
        }

        public TierData GetScore(int cup, int tierID)
        {
            TierData d = new TierData();
            if (jsonNode == null || jsonNode["rewards"] == null)
            {
                Debug.LogWarning("[Prices] GetScore sin rewards_and_prices todavía: los pido y uso 0");
                EnsureLoaded();
                return d;
            }
            try {
                string win = jsonNode["rewards"]["matches"][cup.ToString()][tierID.ToString()]["win"];
                string bonus = jsonNode["rewards"]["matches"][cup.ToString()][tierID.ToString()]["bonus"];


                d.win = float.Parse(win);
                d.bonus = float.Parse(bonus);

                print("GetScore cup: " + cup + "   tier:" + tierID + "  win " + d.win + "  bonus " + d.bonus);
            } catch (Exception e) {
                Debug.LogError(e.Message);
            }

            return d;
        }
        public List<int> GetPricesHard() // hardPacks or softPacks
        {
            List<int> arr = new List<int>();

            foreach (string branchKey in jsonNode["prices"]["hardPacks"].Keys)
            {
                int value = int.Parse(jsonNode["prices"]["hardPacks"][branchKey].Value);
                arr.Add(value);
            }
            return arr;
        }
        public List<SoftData> GetPricesSoft() // hardPacks or softPacks
        {
            List<SoftData> arr = new List<SoftData>();

            foreach (string branchKey in jsonNode["prices"]["softPacks"].Keys)
            {
                SoftData sd = new SoftData();
                sd.hard = int.Parse(jsonNode["prices"]["softPacks"][branchKey]["hard"].Value);
                sd.soft = int.Parse(jsonNode["prices"]["softPacks"][branchKey]["soft"].Value);
                arr.Add(sd);
            }
            return arr;
        }

        public int GetUpgradeStatPrice(DB.DBUserData.DBCharacterData characterData) {
            SimpleJSON.JSONNode rarityPrices = jsonNode["players"]["upgrade"][((FigusData.rarities)characterData.rarity).ToString()];
            for(int i= 0; i < 6-characterData.rarity; i++) {
                int tierLimit = 0;
                for (int j = 0; j < 10; j++) tierLimit += int.Parse(rarityPrices["statsPerLevel"][(i * 10) + j]);
                if (characterData.upgraded_stats < tierLimit)
                    return int.Parse(rarityPrices["pricePerStat"][i]);
            }
            return int.Parse(rarityPrices["pricePerStat"][5 - characterData.rarity]);
        }
    }

    
}
