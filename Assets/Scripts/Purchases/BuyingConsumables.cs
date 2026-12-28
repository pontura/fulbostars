using Fulbo;
using Fulbo.DB;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Purchasing;

namespace Purchasing
{
    /// <summary>
    /// Compras in-app de galaxium (moneda dura) con Unity IAP 5 / Google Play Billing.
    /// Productos consumibles: com.yaguar.fulbostars.fulbo1 .. fulbo5 (pack 1..5).
    ///
    /// Flujo: Google cobra → OnPurchasePending → el servidor valida el purchaseToken y acredita
    /// (/users/me/coins/purchaseHard/{pack}) → recién ahí se confirma (consume) en Google.
    /// Si la app se cierra antes de confirmar, la compra vuelve a llegar como pendiente al reconectar
    /// y el servidor (idempotente) responde ok sin acreditar dos veces.
    /// </summary>
    public class BuyingConsumables : MonoBehaviour
    {
        public const int TotalPacks = 5;

        /// Se dispara cuando llegan los precios localizados de la tienda.
        public static Action OnPricesReady = delegate { };

        PurchasingController controller;
        string storeName;
        bool connected;
        bool productsFetched;

        Action<bool> onReady;
        readonly HashSet<string> persisting = new HashSet<string>();

        public bool IsReady => connected && productsFetched;

        string ProductId(int packID) => Data.Instance.GetPurchaseURL() + packID;

        int PackOf(string productId)
        {
            string prefix = Data.Instance.GetPurchaseURL();
            if (productId == null || !productId.StartsWith(prefix)) return 0;
            int.TryParse(productId.Substring(prefix.Length), out int id);
            return id;
        }

        public async void Init()
        {
            if (controller != null) return;
            if (Application.platform != RuntimePlatform.Android && !Application.isEditor) return;
            try
            {
                storeName = UnityIAPServices.GetDefaultStore();
                controller = new PurchasingController(storeName);

                controller.OnStoreConnected += OnStoreConnected;
                controller.OnStoreDisconnected += OnStoreDisconnected;
                controller.OnProductsFetched += OnProductsFetched;
                controller.OnProductsFetchFailed += OnProductsFetchFailed;
                controller.OnPurchasesFetched += OnPurchasesFetched;
                controller.OnPurchasesFetchFailed += OnPurchasesFetchFailed;
                controller.OnPurchasePending += OnPurchasePending;
                controller.OnPurchaseConfirmed += OnPurchaseConfirmed;
                controller.OnPurchaseFailed += OnPurchaseFailed;
                controller.OnPurchaseDeferred += OnPurchaseDeferred;

                // Las compras cobradas pero no confirmadas (app cerrada a mitad) se reprocesan al traer las compras.
                controller.ProcessPendingOrdersOnPurchasesFetched(true, storeName);

                Debug.Log("[IAP] Conectando con " + storeName);
                await controller.Connect();
            }
            catch (Exception e)
            {
                Debug.LogWarning("[IAP] No se pudo inicializar: " + e.Message);
            }
        }

        void OnStoreConnected(string store)
        {
            connected = true;
            var defs = new List<ProductDefinition>();
            for (int a = 1; a <= TotalPacks; a++)
                defs.Add(new ProductDefinition(ProductId(a), ProductType.Consumable));
            controller.FetchProducts(defs, storeName);
        }

        void OnStoreDisconnected(string store, StoreConnectionFailureDescription description)
        {
            connected = false;
            Debug.LogWarning("[IAP] Tienda desconectada: " + description.message);
        }

        void OnProductsFetched(string store, List<Product> products)
        {
            productsFetched = true;
            Debug.Log("[IAP] Productos: " + string.Join(", ", products.Select(p => p.definition.id + "=" + p.metadata.localizedPriceString)));
            OnPricesReady();
            controller.FetchPurchases(storeName);
        }

        void OnProductsFetchFailed(string store, ProductFetchFailed failure)
        {
            Debug.LogWarning("[IAP] Falló traer productos (" + failure.FailedFetchProducts.Count + "): " + failure.FailureReason);
        }

        void OnPurchasesFetched(string store, Orders orders) { }

        void OnPurchasesFetchFailed(string store, PurchasesFetchFailureDescription description)
        {
            Debug.LogWarning("[IAP] Falló traer compras: " + description.message);
        }

        /// Precios localizados de los packs 1..5 (vacío si la tienda todavía no respondió).
        public List<string> GetPrices()
        {
            var arr = new List<string>();
            for (int a = 1; a <= TotalPacks; a++)
            {
                Product p = controller != null && productsFetched ? controller.GetProductById(ProductId(a), storeName) : null;
                arr.Add(p != null && p.availableToPurchase ? p.metadata.localizedPriceString : "");
            }
            return arr;
        }

        public void BuyHardCurrency(int packID, Action<bool> OnReady)
        {
            Product product = IsReady ? controller.GetProductById(ProductId(packID), storeName) : null;
            if (product == null || !product.availableToPurchase)
            {
                if (controller == null) Init();
                Events.OnPopup(T("store_unavailable", "Store not available. Try again later.", "La tienda no está disponible. Probá más tarde."), null);
                OnReady?.Invoke(false);
                return;
            }
            onReady = OnReady;
            Events.OnLoadingPanel(true);
            controller.PurchaseProduct(product);
        }

        void OnPurchasePending(string store, PendingOrder order)
        {
            Product product = order.CartOrdered.Items().FirstOrDefault()?.Product;
            int packID = PackOf(product?.definition.id);
            string token = order.Info.TransactionID;
            if (packID == 0 || string.IsNullOrEmpty(token))
            {
                Debug.LogWarning("[IAP] Orden pendiente sin producto/token reconocible: " + product?.definition.id);
                return;
            }
            if (!persisting.Add(token)) return; // ya se está acreditando

            Debug.Log("[IAP] Cobrado " + product.definition.id + ", acreditando en el servidor…");
            DBManager.Instance.DbCoins.Save(packID, token, (ok, result) =>
            {
                persisting.Remove(token);
                if (ok)
                {
                    // Solo se consume en Google cuando el servidor ya acreditó.
                    controller.ConfirmPurchase(order);
                    DBEvents.LoadUserData(OnUserLoaded);
                }
                else
                    Debug.LogWarning("[IAP] El servidor no acreditó la compra (se reintenta al reconectar): " + result);
                Finish(ok);
            });
        }

        void OnPurchaseConfirmed(string store, Order order)
        {
            if (order is FailedOrder failed)
                Debug.LogWarning("[IAP] Falló confirmar la compra: " + failed.FailureReason + " " + failed.Details);
            else
                Debug.Log("[IAP] Compra confirmada");
        }

        void OnPurchaseFailed(string store, FailedOrder order)
        {
            Debug.Log("[IAP] Compra fallida: " + order.FailureReason + " " + order.Details);
            if (order.FailureReason != PurchaseFailureReason.UserCancelled)
                Events.OnPopup(T("purchase_failed", "Purchase failed.", "La compra falló.") + " (" + order.FailureReason + ")", null);
            Finish(false);
        }

        void OnPurchaseDeferred(string store, DeferredOrder order)
        {
            Events.OnPopup(T("purchase_deferred", "The store is processing your purchase. It will be credited in a few minutes.", "La tienda está procesando tu compra. Se acreditará en unos minutos."), null);
            Finish(false);
        }

        void Finish(bool ok)
        {
            Events.OnLoadingPanel(false);
            var cb = onReady;
            onReady = null;
            cb?.Invoke(ok);
        }

        static string T(string key, string en, string es)
        {
            string t = Data.Instance.texts != null ? Data.Instance.texts.Get(key) : "";
            if (!string.IsNullOrEmpty(t)) return t;
            return Data.Instance.langsManager != null && Data.Instance.langsManager.GetLang() == "es" ? es : en;
        }

        void OnUserLoaded()
        {
            Events.OnBuyReady();
            Events.RefreshHardCurrency(DBManager.Instance.DbUserData.data.hard_currency);
            Events.RefreshScore(DBManager.Instance.DbUserData.data.score);
        }
    }
}
