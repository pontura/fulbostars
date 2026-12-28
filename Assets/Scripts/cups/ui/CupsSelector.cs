using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Fulbo.UI
{
    public class CupsSelector : MonoBehaviour
    {
        [SerializeField] Transform container;
        [SerializeField] CupButton button;
        [SerializeField] Scrollbar scrollbar;

        List<CupButton> buttons;
        CupsScreen cupsScreen;

        public void Init(CupsScreen cupsScreen, int cupID)
        {
            this.cupsScreen = cupsScreen;
            buttons = new List<CupButton>();
            Utils.RemoveAllChildsIn(container);
            int id = 0;
            List<CupsData.CupData> arr = CupsData.Instance.GetUnlockedCups();
            print(arr.Count);
            bool unlocked = DB.DBManager.Instance.DbUserData.data.gameData.cups.unlockedCup;
            int lastUnlockedIndex=0;
            Data.Instance.onBoardingManager.CheckFirstCupWin();
            foreach (CupsData.CupData c in arr)
            {
                CupButton b = Instantiate(button, container);
                b.Init(id, Clicked);
                b.Init(c, c.tier);

                // if ((cupID == 0 && id == 0) || cupID == c.id)
                if (c.available)
                {
                    if (unlocked && c.tier == 1) {
                        b.ShowUnlocked();
                    } else
                        b.SetState(true);
                    b.name = "CupButton" + id;
                    lastUnlockedIndex = id;
                }
                else
                {
                    b.SetState(false);
                }

                id++;
                buttons.Add(b);
            }
            scrollbar.value = (float)lastUnlockedIndex / ((float)id - 1);

            if(lastUnlockedIndex>0)
                Data.Instance.onBoardingManager.CheckLoseCup("CupButton"+ (lastUnlockedIndex-1));
        }
        void Clicked(int id)
        {
            CupButton b = buttons[id];
            int cupID = b.data.id;
            int tier = b.tier;

            DB.DBCupsData cups = DB.DBManager.Instance.DbUserData.data.gameData.cups;
            DB.DBCupsData.DBCupLevelData levelData = cups.GetLastLevelForCup(cupID, tier);



            int levelID = 0;
            if (levelData != null)
                levelID = levelData.levelID;
            else
                levelID = CupsData.Instance.GetAllLevelsFromCup(cupID, tier)[0].id;

            LevelData ld = CupsData.Instance.GetLevelData(cupID, tier, levelID);
            Data.Instance.matchData.InitLevel(ld);
            cupsScreen.InitLevel(cupID, tier);
        }
    }
}
