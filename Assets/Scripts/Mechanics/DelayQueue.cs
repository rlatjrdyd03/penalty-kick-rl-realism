using System;

namespace PenaltyKick.Mechanics
{
    /// <summary>
    /// 관측 지연 큐: 매 결정 스텝마다 지금 값을 넣으면(Push) delaySteps 스텝 전 값을 돌려준다.
    /// 키퍼: delaySteps = BotSpec.GoalieDelaySteps(6) → 0.24초 전 관측.
    /// 처음 delaySteps 스텝 동안은 Reset 때 넣은 시작 값을 돌려준다 (판 시작 장면을 보고 있는 셈).
    /// 주의: Push는 결정 스텝마다 정확히 한 번. 물리 스텝마다 부르면 지연 시간이 달라진다.
    /// </summary>
    public sealed class DelayQueue<T>
    {
        readonly T[] buffer;        // 크기 delaySteps + 1인 원형 버퍼
        int head;                   // 다음에 쓸 자리

        public DelayQueue(int delaySteps)
        {
            if (delaySteps < 0) throw new ArgumentOutOfRangeException(nameof(delaySteps), "0 이상이어야 합니다.");
            DelaySteps = delaySteps;
            buffer = new T[delaySteps + 1];
        }

        public int DelaySteps { get; }

        /// <summary>마지막 Push가 돌려준 지연된 값.</summary>
        public T Delayed { get; private set; }

        /// <summary>판이 시작될 때: 기록을 지우고 모든 칸을 시작 값으로 채운다.</summary>
        public void Reset(T initial)
        {
            for (int i = 0; i < buffer.Length; i++) buffer[i] = initial;
            head = 0;
            Delayed = initial;
        }

        /// <summary>지금 값을 넣고, delaySteps 스텝 전 값을 돌려준다.</summary>
        public T Push(T current)
        {
            buffer[head] = current;                         // 지금 값을 기록
            head = (head + 1) % buffer.Length;              // 다음 칸 = 가장 오래된 값이 있는 칸
            Delayed = buffer[head];                         // 가장 오래된 값 = delaySteps 스텝 전
            if (DelaySteps == 0) Delayed = current;         // 지연 0이면 지금 값 그대로
            return Delayed;
        }
    }
}
