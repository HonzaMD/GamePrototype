using UnityEngine;

namespace Assets.Scripts.Stuff
{
    [CreateAssetMenu]
    public class TreeSettings : ScriptableObject
    {
        [Header("Rust")]
        public float GrowthInterval = 5f;
        public float GrowthIntervalRandom = 1f;
        public int MaxSegments = 50;

        [Header("Vetveni")]
        public float BranchWeight = 0.3f;
        public float NearBranchWeight = 0.2f;
        public float EndBranchPenalty = 0.2f;
        [Tooltip("Jak moc preferovat rust blizko X stredu stromu. 0 = zadna preference, vetsi = silnejsi preference")]
        public float CenterPreference = 1f;
        [Tooltip("Exponent pro preferenci rustu nahoru. 1 = linearni, vetsi = silnejsi preference nahoru")]
        public float UpExponent = 3f;

        [Header("Koreny")]
        public float RootUpExponent = 3f;
        public float UndergroundBalanceWeight = -1.3f;
        public float BalanceWeight = 1f;

        [Header("Fyzika")]
        public float BaseMass = 1.2f;
        public float BaseSpStretchLimit = 40f;
        public float BaseSpCompressLimit = 40f;
        public float BaseSpMomentLimit = 25f;
        [Tooltip("Stretch/Compress limit = Base * level^exp")]
        public float SpForceExponent = 2.5f;
        [Tooltip("Moment limit = Base * level^exp")]
        public float SpMomentExponent = 3f;

        [Header("Tloustka")]
        public int MaxThicknessLevel = 5;
        [Tooltip("Scale XZ = ScaleConstant + level * ScalePerLevel")]
        public float ScaleConstant = 0.03f;
        public float ScalePerLevel = 0.07f;

        [Header("Plody")]
        public Placeable FruitPrefab;
        [Tooltip("Pokus o plod kazdy N-ty tick rustu")]
        public int FruitTickInterval = 10;
        public float FruitBaseChance = 0.3f;
        [Tooltip("Pod timto poctem nadzemnich segmentu strom neplodi")]
        public int FruitMinSegments = 8;
        [Tooltip("Od tohoto poctu nadzemnich segmentu je faktor velikosti 1")]
        public int FruitFullSegments = 18;
        [Tooltip("Sance * FruitCountDecay^pocetPlodu")]
        public float FruitCountDecay = 0.5f;
        [Tooltip("Elementy na jeden hod: pri N elementech sance p, pri 2N jako 2 hody atd.")]
        public float FruitElementsPerRoll = 10f;
        [Tooltip("Nasobic sance pri 0 elementech (mezi 0 a N linearne)")]
        public float FruitZeroElementFactor = 0.02f;
        [Tooltip("Nasobic sance pri -N elementech (pod 0 exponencialne)")]
        public float FruitDebtElementFactor = 0.002f;
        [Tooltip("Cena plodu v elementech, rovnym dilem z korenu")]
        public int FruitCost = 6;
        [Tooltip("Vaha mista: nevertikalni predposledni segment")]
        public float FruitPreferredWeight = 1f;
        [Tooltip("Vaha mista: ostatni segmenty")]
        public float FruitOtherWeight = 0.1f;
        [Tooltip("Mezera mezi spodkem vetve a plodem")]
        public float FruitGap = 0.1f;
        [Tooltip("Sance na aktivaci a odpojeni plodu pri -FruitElementsPerRoll elementech (log2 rust s dluhem, pri >= 0 elementech nula)")]
        public float FruitActivateBaseChance = 0.3f;
        [Tooltip("Plod se neaktivuje, pokud je ve ctverci +-FruitMonsterRadius prisera, na kterou se promenuje")]
        public float FruitMonsterRadius = 12f;

        [Header("Listnate vetve (vyhodnocuji se s plody, kazdy FruitTickInterval tick)")]
        public Placeable BranchPrefab;
        [Tooltip("Sance, ze strom pod cilovym poctem vetvi jednu prida")]
        public float BranchGrowChance = 0.5f;
        [Tooltip("Sance, ze strom nad cilovym poctem (s hysterezi) jednu shodi")]
        public float BranchDropChance = 0.3f;
        [Tooltip("Vetvi na nadzemni segment pri 0 a mene elementech")]
        public float BranchesAtZero = 0.1f;
        [Tooltip("Vetvi na nadzemni segment pri BranchRefElements elementech (mezi tim logaritmicky)")]
        public float BranchesAtRef = 2f;
        public float BranchRefElements = 30f;
        [Tooltip("Hystereze: shazuje az kdyz pocet > cil * BranchDropMargin + 1")]
        public float BranchDropMargin = 1.3f;
        [Tooltip("Odklon vetve od smeru segmentu (vlevo nebo vpravo), nahodne mezi From a To [stupne]")]
        public float BranchAngleFrom = 15f;
        public float BranchAngleTo = 30f;
        [Tooltip("Jak daleko pred koncem segmentu vetev vyrusta")]
        public float BranchEndOffset = 0.1f;

        public float GetGrowthDelay() => GrowthInterval + Random.Range(-GrowthIntervalRandom, GrowthIntervalRandom);

        // naSegment = Zero + (Ref - Zero) * log(1 + E) / log(1 + RefElements); pri E <= 0 uz neklesa
        public int GetBranchTarget(int aboveGround, int elements)
        {
            float k = Mathf.Log(1f + Mathf.Max(0, elements)) / Mathf.Log(1f + Mathf.Max(1f, BranchRefElements));
            return Mathf.RoundToInt(aboveGround * (BranchesAtZero + (BranchesAtRef - BranchesAtZero) * k));
        }

        public int GetThicknessLevel(int segmentCount)
        {
            float ratio = (float)segmentCount / MaxSegments;
            int level = Mathf.CeilToInt(ratio * MaxThicknessLevel);
            return Mathf.Clamp(level, 1, MaxThicknessLevel);
        }
    }
}
