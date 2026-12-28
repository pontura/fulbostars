using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using static Fulbo.DB.DBCupsData;

namespace Fulbo.UI
{
    public class CupsTiersSelector : MonoBehaviour
    {
        [SerializeField] Transform container;
        [SerializeField] CupButton button;
        List<CupButton> buttons;
        CupsScreen cupsScreen;
        [SerializeField] ButtonCustom cupsButton;

        private void Start()
        {
            cupsButton.Init(0, LevelsClicked);
        }
        void LevelsClicked(int id)
        {
            cupsScreen.ShowCupsScreen();
        }
        public void Init(CupsScreen cupsScreen, int cupID, int tier)
        {
            CupsData.CupData c = CupsData.Instance.GetCup(cupID);
            GameObject go = c.GetAssetCup();

            Utils.RemoveAllChildsIn(container);
            if (go != null)
            {
                GameObject cupNew = Instantiate(go, container);
                CupsData.Instance.AddTier(cupNew, tier);
            }

            this.cupsScreen = cupsScreen;
            buttons = new List<CupButton>();
            Utils.RemoveAllChildsIn(container);

            DB.DBCupsData DBcups = DB.DBManager.Instance.DbUserData.data.gameData.cups;


            List<DBCupData> arr = DBcups.GetPlayedCupsID();
            int id = 0;
            foreach (CupsData.CupData cd in CupsData.Instance.GetTiersForCup(cupID))
            {
                CupButton b = Instantiate(button, container);
                b.Init(id, Clicked);
                CupsData.CupData cupData = CupsData.Instance.GetCup(cd.id);
                b.Init(cupData, cd.tier, true);
                buttons.Add(b);
                id++;
                DB.DBCupsData.DBCupData dbcup = DBcups.GetCup(cd.id, cd.tier);
                if (dbcup != null) {
                    if (dbcup.timesWon > 0)
                        b.SetTierWon();
                    if (cd.tier == tier)                         
                        b.SetSelected(true);
                    else 
                        b.SetSelected(false);                    
                    b.SetState(true);                   
                }
                else
                    b.SetState(false);
            }

            if (DB.DBManager.Instance.DbUserData.data.gameData.cups.HasUnlockedCupTier(cupID))
                Data.Instance.onBoardingManager.SecondTierUnlocked();

        }
        CupButton buttonClicked;
        void Clicked(int id)
        {
            buttonClicked = buttons[id];

            DB.DBCupsData DBcups = DB.DBManager.Instance.DbUserData.data.gameData.cups;

            LevelData ld = Data.Instance.matchData.levelData;

            if (buttonClicked.data.id == ld.cupID && buttonClicked.tier == ld.cupID) return;

            int cupID = ld.cupID;
            int tier = ld.tier;
            int totalMatches = DBcups.GetTotalMatchesPlayedForCup(cupID, tier);

            if (totalMatches > 0)
                Events.OnConfirmPanel(Data.Instance.texts.Get("exit_cup_title"), Data.Instance.texts.Get("exit_cup_text"), OnConfirm, "confirm", "cancel");
            else
                OnConfirm(true);
        }
        void OnConfirm(bool go)
        {
            if (go)
            {
                CupsData.Instance.EndCup();
                DB.DBManager.Instance.DbUserData.data.gameData.cups.ResetProgress();
                AudioManager.Instance.PlaySoundOneShot("ui", "ui/ui_play_now");
                LevelData ld = CupsData.Instance.GetAllLevelsFromCup(buttonClicked.data.id, buttonClicked.tier)[0];
                Data.Instance.matchData.InitLevel(ld);
                int cupID = buttonClicked.data.id;
                int tier = buttonClicked.tier;
                cupsScreen.InitLevel(cupID, tier);
                CupsData.Instance.ForceOpen(cupID, tier);
            }
        }
    }
}
