using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

public interface IActiveObject
{
    bool PendingRemove { get; set; }
    void GameUpdate();
    void GameFixedUpdate();
}


public interface IActiveObject1Sec
{
    void GameUpdate1Sec();
}

public interface IActiveObject20Sec
{
    /// <summary>
    /// Spravuje GameUpdates20Sec, 0 = neaktivni. Implementor jen drzi hodnotu.
    /// </summary>
    int Active20SecToken { get; set; }
    /// <param name="dt">cas od aktivace nebo od posledniho volani</param>
    void GameUpdate20Sec(float dt);
}


public interface IFixedUpdateOnce
{
    int ActiveTag { get; set; }
    void DoFixedUpdate();
}
