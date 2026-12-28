using UnityEngine;
using System.Collections;
using UnityEngine.UI;
using System;

namespace Fulbo.UI
{
    public class BackButton : MonoBehaviour
    {
        types type;
        [SerializeField] Image image;
        [SerializeField] Sprite[] assets;

        public enum types
        {
            BACK,
            HOME
        }
        void Start()
        {
            Events.OnBackActive += OnBackActive;
            Events.EndGame += EndGame;
        }
        void OnDestroy()
        {            
            Events.OnBackActive -= OnBackActive;
            Events.EndGame -= EndGame;
        }

        // OnBackActive / EndGame son del flujo de PC (fiesta, torneo, fixture).
        // En el modo historia el botón lo maneja UICanvas.SetBackButton, y la tecla "atrás" de Android
        // (que llega como Esc) no tiene que mandar al menú de PC.
        bool IsPartyFlow()
        {
            return Data.Instance != null && Data.Instance.mode == Data.modes.PARTYMODE;
        }
        private void EndGame()
        {
            if (!IsPartyFlow()) return;
            if(!Data.Instance.settings.mainSettings.isArcade && !gameObject.activeSelf)
                return;
            Clicked();  
        }

        void OnBackActive(bool isOn)
        {
            if (!IsPartyFlow()) return;
            SetActive(isOn);
        }
        public void Clicked()
        {
            Data.Instance.Back();
        }
        public void SetActive(bool isOn)
        {
            gameObject.SetActive(isOn);
        }
        public void SetType(types t)
        {
            type = t;
            switch(t )
            {
                case types.BACK:
                    image.sprite = assets[0]; break;
                case types.HOME:
                    image.sprite = assets[1]; break;
            }
        }
    }
}
