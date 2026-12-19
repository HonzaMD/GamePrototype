using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;
using UnityEngine.Assertions;

namespace Assets.Scripts.Utils
{
    internal class GameUpdates20Sec : IActiveObject
    {
        public bool PendingRemove { get; set; }

        private const float MinDelta = 15;
        private const float Delta = 20;
        private const float MaxDelta = 25;
        
        // Token odlisi platny zaznam od zastaraleho: po Deactivate zustava zaznam ve fronte, dokud nevyprsi,
        // a nova aktivace dostane jiny token, takze se objekt nezavola dvakrat.
        private readonly struct Entry
        {
            public readonly IActiveObject20Sec Obj;
            public readonly int Token;
            public readonly float Time;
            public readonly float LastTime;

            public Entry(IActiveObject20Sec obj, int token, float time, float lastTime)
            {
                Obj = obj;
                Token = token;
                Time = time;
                LastTime = lastTime;
            }
        }

        private readonly Queue<Entry> workList = new();
        private int activeCount;
        private int lastToken;
        private float topTime;


        public void Activate(IActiveObject20Sec activeObject)
        {
            if (activeObject.Active20SecToken != 0)
                return;

            lastToken++;
            if (lastToken == 0)
                lastToken = 1;
            activeObject.Active20SecToken = lastToken;
            activeCount++;

            var now = Time.time;
            topTime = Mathf.Max(now, topTime);
            PlanEvent(activeObject, lastToken, now);
        }

        private void PlanEvent(IActiveObject20Sec activeObject, int token, float now)
        {
            float nextTime = Mathf.Min(now + MaxDelta, topTime + Delta / (activeCount + Delta * 20));
            Assert.IsTrue(nextTime >= topTime);
            topTime = nextTime;
            workList.Enqueue(new Entry(activeObject, token, nextTime, now));
        }

        public void Deactivate(IActiveObject20Sec activeObject)
        {
            if (activeObject.Active20SecToken != 0)
            {
                activeObject.Active20SecToken = 0;
                activeCount--;
            }
        }


        public void GameUpdate()
        {
            var now = Time.time;
            topTime = Mathf.Max(now + MinDelta, topTime);
            while (workList.Count > 0 && workList.Peek().Time <= now)
            {
                var e = workList.Dequeue();
                if (e.Obj.Active20SecToken != e.Token)
                    continue;

                e.Obj.GameUpdate20Sec(now - e.LastTime);

                // callback se mohl odregistrovat (i znovu zaregistrovat s novym tokenem)
                if (e.Obj.Active20SecToken == e.Token)
                    PlanEvent(e.Obj, e.Token, now);
            }
        }

        public void GameFixedUpdate()
        {
        }
    }
}
