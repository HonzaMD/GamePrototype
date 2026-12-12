using Assets.Scripts.Core;

namespace Assets.Scripts.Bases
{
    // Aktivace hodem (Ksid.ActivatesByThrow).
    interface IThrowActivate
    {
        void Activate();
    }

    // Pouziti drzene veci (Ksid.ActivatesInHand). Bezi ve FixedUpdate, podminky si testuje sam znovu.
    interface IHoldActivate
    {
        void Activate(Character3 character);
    }

    // Drzena vec, ktera pred klikem nastavuje kurzor nebo popis (Ksid.AimsInHand). Vola se kazdy Update.
    // S ActionKind.HandActivate si klik zabere pred interakci se svetem, s Default ho necha volny.
    interface IHandAimer
    {
        void UpdateAim(Character3 character, PlayerAction action);
    }

    // Objekt ve svete, se kterym jde interagovat klikem (Ksid.Interactive).
    interface IInteractive
    {
        // true = klik patri me: nastavi kurzor do action a dal se nehleda. Dosah a dalsi podminky resi objekt.
        // Vola se kazdy Update pod mysi a znovu ve FixedUpdate tesne pred Interact (tam se action nekresli).
        bool CanInteract(Character3 character, PlayerAction action);
        void Interact(Character3 character);
    }
}
