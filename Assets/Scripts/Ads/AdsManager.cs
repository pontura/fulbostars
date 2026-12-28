using System;
using GoogleMobileAds.Api;
using GoogleMobileAds.Ump.Api;
using UnityEngine;

namespace Fulbo.Admob
{
    // Publicidad con Google AdMob (plugin Google Mobile Ads, Assets/GoogleMobileAds).
    // El juego pide anuncios solo por eventos:
    //   Events.AdsWatchVideo(ok => ...)        rewarded: ok = true si el jugador lo vio completo
    //   Events.AdsWatchInterstitial(ok => ...) interstitial: se llama al cerrarse (o enseguida si no hay)
    // El App ID real va en Assets > Google Mobile Ads > Settings (lo agrega al AndroidManifest en el build).
    public class AdsManager : MonoBehaviour
    {
        // Bloques reales de la cuenta de AdMob (app "Fulbo Stars").
        const string RewardedId = "ca-app-pub-8020375677236495/1558988933";
        const string InterstitialId = "ca-app-pub-8020375677236495/1129412397";

        // Bloques de prueba de Google: en el Editor, en DEV y en builds de desarrollo.
        // Nunca mirar ni tocar los anuncios reales propios: AdMob puede suspender la cuenta por tráfico inválido.
        const string TestRewardedId = "ca-app-pub-3940256099942544/5224354917";
        const string TestInterstitialId = "ca-app-pub-3940256099942544/1033173712";

        RewardedAd rewarded;
        InterstitialAd interstitial;
        bool initialized;
        bool loadingRewarded;
        bool loadingInterstitial;
        int rewardedRetries;
        int interstitialRetries;

        Action<bool> onRewardedDone;
        Action<bool> onInterstitialDone;
        bool rewardEarned;

        bool UseTestAds =>
            Application.isEditor
            || Debug.isDebugBuild
            || DB.DBManager.Instance == null
            || DB.DBManager.Instance.versionMode == DB.DBManager.versionModes.DEV;

        string RewardedUnit => UseTestAds ? TestRewardedId : RewardedId;
        string InterstitialUnit => UseTestAds ? TestInterstitialId : InterstitialId;

        void Start()
        {
            Events.AdsWatchVideo += AdsWatchVideo;
            Events.AdsWatchInterstitial += AdsWatchInterstitial;

            // Los callbacks del SDK llegan en el hilo de Android: así se ejecutan en el de Unity.
            MobileAds.RaiseAdEventsOnUnityMainThread = true;
            RequestConsentThenInit();
        }

        void OnDestroy()
        {
            Events.AdsWatchVideo -= AdsWatchVideo;
            Events.AdsWatchInterstitial -= AdsWatchInterstitial;
            if (rewarded != null) rewarded.Destroy();
            if (interstitial != null) interstitial.Destroy();
        }

        // ---------- consentimiento (GDPR / Reino Unido) e inicialización ----------

        void RequestConsentThenInit()
        {
            // Si ya dio consentimiento en una sesión anterior, se puede empezar a cargar enseguida.
            if (ConsentInformation.CanRequestAds()) Init();

            ConsentInformation.Update(new ConsentRequestParameters(), updateError =>
            {
                if (updateError != null)
                {
                    Debug.LogWarning("[Ads] Consentimiento: " + updateError.Message);
                    if (ConsentInformation.CanRequestAds()) Init();
                    return;
                }
                // Muestra el formulario solo donde la ley lo exige (Europa, Reino Unido, etc.).
                ConsentForm.LoadAndShowConsentFormIfRequired(formError =>
                {
                    if (formError != null) Debug.LogWarning("[Ads] Formulario de consentimiento: " + formError.Message);
                    if (ConsentInformation.CanRequestAds()) Init();
                });
            });
        }

        void Init()
        {
            if (initialized) return;
            initialized = true;
            MobileAds.Initialize(status =>
            {
                Debug.Log("[Ads] AdMob inicializado" + (UseTestAds ? " (anuncios de prueba)" : ""));
                LoadRewarded();
                LoadInterstitial();
            });
        }

        // ---------- rewarded ----------

        void LoadRewarded()
        {
            if (loadingRewarded || (rewarded != null && rewarded.CanShowAd())) return;
            loadingRewarded = true;
            RewardedAd.Load(RewardedUnit, new AdRequest(), (ad, error) =>
            {
                loadingRewarded = false;
                if (error != null || ad == null)
                {
                    Debug.LogWarning("[Ads] Rewarded no cargó: " + (error != null ? error.GetMessage() : "sin anuncio"));
                    RetryLater(nameof(LoadRewarded), ++rewardedRetries);
                    return;
                }
                rewardedRetries = 0;
                if (rewarded != null) rewarded.Destroy();
                rewarded = ad;
                rewarded.OnAdFullScreenContentClosed += OnRewardedClosed;
                rewarded.OnAdFullScreenContentFailed += err =>
                {
                    Debug.LogWarning("[Ads] Rewarded no se pudo mostrar: " + err.GetMessage());
                    FinishRewarded(false);
                };
            });
        }

        void AdsWatchVideo(Action<bool> onDone)
        {
            if (rewarded == null || !rewarded.CanShowAd())
            {
                LoadRewarded();
                Events.OnPopup(Data.Instance.texts.Get("no_available_ads"), () => { if (onDone != null) onDone(false); });
                return;
            }
            onRewardedDone = onDone;
            rewardEarned = false;
            PauseGame(true);
            rewarded.Show(reward => rewardEarned = true);
        }

        void OnRewardedClosed()
        {
            FinishRewarded(rewardEarned);
        }

        void FinishRewarded(bool ok)
        {
            PauseGame(false);
            if (rewarded != null) { rewarded.Destroy(); rewarded = null; }
            LoadRewarded(); // el siguiente, para que esté listo
            Action<bool> cb = onRewardedDone;
            onRewardedDone = null;
            if (cb != null) cb(ok);
        }

        // ---------- interstitial ----------

        void LoadInterstitial()
        {
            if (loadingInterstitial || (interstitial != null && interstitial.CanShowAd())) return;
            loadingInterstitial = true;
            InterstitialAd.Load(InterstitialUnit, new AdRequest(), (ad, error) =>
            {
                loadingInterstitial = false;
                if (error != null || ad == null)
                {
                    Debug.LogWarning("[Ads] Interstitial no cargó: " + (error != null ? error.GetMessage() : "sin anuncio"));
                    RetryLater(nameof(LoadInterstitial), ++interstitialRetries);
                    return;
                }
                interstitialRetries = 0;
                if (interstitial != null) interstitial.Destroy();
                interstitial = ad;
                interstitial.OnAdFullScreenContentClosed += () => FinishInterstitial();
                interstitial.OnAdFullScreenContentFailed += err =>
                {
                    Debug.LogWarning("[Ads] Interstitial no se pudo mostrar: " + err.GetMessage());
                    FinishInterstitial();
                };
            });
        }

        void AdsWatchInterstitial(Action<bool> onDone)
        {
            // Un interstitial nunca debe trabar el juego: si no hay, se sigue de largo.
            if (interstitial == null || !interstitial.CanShowAd())
            {
                LoadInterstitial();
                if (onDone != null) onDone(true);
                return;
            }
            onInterstitialDone = onDone;
            PauseGame(true);
            interstitial.Show();
        }

        void FinishInterstitial()
        {
            PauseGame(false);
            if (interstitial != null) { interstitial.Destroy(); interstitial = null; }
            LoadInterstitial();
            Action<bool> cb = onInterstitialDone;
            onInterstitialDone = null;
            if (cb != null) cb(true);
        }

        // ---------- utilidades ----------

        // Reintenta con espera creciente (2, 4, 8... hasta 64 segundos), como recomienda AdMob.
        void RetryLater(string method, int attempt)
        {
            float delay = Mathf.Pow(2, Mathf.Clamp(attempt, 1, 6));
            Invoke(method, delay);
        }

        // Mientras se ve el anuncio, el juego no suena.
        void PauseGame(bool paused)
        {
            AudioListener.pause = paused;
        }
    }
}
