// The MIT License(MIT)
// 
// Copyright (c) 2017 Hangfire OÜ
// 
// Permission is hereby granted, free of charge, to any person obtaining a copy
// of this software and associated documentation files (the "Software"), to deal
// in the Software without restriction, including without limitation the rights
// to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
// copies of the Software, and to permit persons to whom the Software is
// furnished to do so, subject to the following conditions:
// 
// The above copyright notice and this permission notice shall be included in all
// copies or substantial portions of the Software.
// 
// THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
// IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
// FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
// AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
// LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
// OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
// SOFTWARE.

using System;

namespace Cronos
{
    internal static class TimeZoneHelper
    {
        // This method is here because .NET Framework, .NET Core and Mono works different when transition from standard time (ST) to
        // daylight saving time (DST) happens.
        // When DST ends you set the clocks backward. If you are in USA it happens on first sunday of November at 2:00 am. 
        // So duration from 1:00 am to 2:00 am repeats twice.
        // .NET Framework and .NET Core consider backward DST transition as [1:00 DST ->> 2:00 DST)--[1:00 ST --> 2:00 ST]. So 2:00 is not ambiguous, but 1:00 is ambiguous.
        // Mono consider backward DST transition as [1:00 DST ->> 2:00 DST]--(1:00 ST --> 2:00 ST]. So 2:00 is ambiguous, but 1:00 is not ambiguous.
        // We have to add 1 tick to ambiguousTime to have the same behavior for all frameworks. Thus 1:00 is ambiguous and 2:00 is not ambiguous. 
        public static bool IsAmbiguousTime(TimeZoneInfo zone, DateTime ambiguousTime)
        {
            return zone.IsAmbiguousTime(ambiguousTime.AddTicks(1));
        }

        public static TimeSpan GetDaylightOffset(TimeZoneInfo zone, DateTime ambiguousDateTime)
        {
            var offsets = GetAmbiguousOffsets(zone, ambiguousDateTime);
            var baseOffset = zone.GetUtcOffset(ambiguousDateTime);

            if (offsets[0] != baseOffset) return offsets[0];
            return offsets[1];
        }

        public static DateTimeOffset GetDaylightTimeStart(TimeZoneInfo zone, DateTime invalidDateTime)
        {
            var dstTransitionDateTime = new DateTime(invalidDateTime.Year, invalidDateTime.Month, invalidDateTime.Day,
                invalidDateTime.Hour, invalidDateTime.Minute, 0, 0, invalidDateTime.Kind);

            dstTransitionDateTime = SkipMinutes(zone, dstTransitionDateTime, 1, IsInvalid);

            var dstOffset = zone.GetUtcOffset(dstTransitionDateTime);

            return new DateTimeOffset(dstTransitionDateTime, dstOffset);
        }

        public static DateTimeOffset GetStandardTimeEnd(TimeZoneInfo zone, DateTime invalidDateTime)
        {
            var dstTransitionDateTime = new DateTime(invalidDateTime.Year, invalidDateTime.Month, invalidDateTime.Day,
                invalidDateTime.Hour, invalidDateTime.Minute, 0, 0, invalidDateTime.Kind);

            dstTransitionDateTime = SkipMinutes(zone, dstTransitionDateTime, -1, IsInvalid);

            var standardOffset = zone.GetUtcOffset(dstTransitionDateTime);
            var lastValidSecond = dstTransitionDateTime.AddMinutes(1).AddSeconds(-1);

            return new DateTimeOffset(lastValidSecond, standardOffset);
        }

        public static DateTimeOffset GetStandardTimeStart(TimeZoneInfo zone, DateTime ambiguousTime, TimeSpan daylightOffset)
        {
            var dstTransitionEnd = GetDstTransitionEndDateTime(zone, ambiguousTime);
            var baseOffset = zone.GetUtcOffset(ambiguousTime);

            return new DateTimeOffset(dstTransitionEnd, daylightOffset).ToOffset(baseOffset);
        }

        public static DateTimeOffset GetAmbiguousIntervalEnd(TimeZoneInfo zone, DateTime ambiguousTime)
        {
            var dstTransitionEnd = GetDstTransitionEndDateTime(zone, ambiguousTime);
            var baseOffset = zone.GetUtcOffset(ambiguousTime);

            return new DateTimeOffset(dstTransitionEnd, baseOffset);
        }

        public static DateTimeOffset GetDaylightTimeEnd(TimeZoneInfo zone, DateTime ambiguousTime, TimeSpan daylightOffset)
        {
            var daylightTransitionEnd = GetDstTransitionEndDateTime(zone, ambiguousTime);

            return new DateTimeOffset(daylightTransitionEnd.AddTicks(-1), daylightOffset);
        }

        private static TimeSpan[] GetAmbiguousOffsets(TimeZoneInfo zone, DateTime ambiguousTime)
        {
            return zone.GetAmbiguousTimeOffsets(ambiguousTime.AddTicks(1));
        }

        private static DateTime GetDstTransitionEndDateTime(TimeZoneInfo zone, DateTime ambiguousDateTime)
        {
            var dstTransitionDateTime = new DateTime(ambiguousDateTime.Year, ambiguousDateTime.Month, ambiguousDateTime.Day,
                ambiguousDateTime.Hour, ambiguousDateTime.Minute, 0, 0, ambiguousDateTime.Kind);

            dstTransitionDateTime = SkipMinutes(zone, dstTransitionDateTime, 1, IsAmbiguous);

            return dstTransitionDateTime;
        }

        private static readonly Func<TimeZoneInfo, DateTime, bool> IsInvalid = (zone, dateTime) => zone.IsInvalidTime(dateTime);
        private static readonly Func<TimeZoneInfo, DateTime, bool> IsAmbiguous = (zone, dateTime) => zone.IsAmbiguousTime(dateTime);

        // Returns the first minute in the given direction for which skip is false.
        // Invalid and ambiguous times are one contiguous interval, so the search doubles
        // the step until it leaves the interval, then does a binary search. The result is
        // the same as a walk of one minute at a time, which is still used near the DateTime limits.
        private static DateTime SkipMinutes(TimeZoneInfo zone, DateTime dateTime, int direction, Func<TimeZoneInfo, DateTime, bool> skip)
        {
            if (!skip(zone, dateTime)) return dateTime;

            var inside = dateTime;
            DateTime outside;
            var step = 1L;

            while (true)
            {
                var room = direction > 0 ? DateTime.MaxValue.Ticks - inside.Ticks : inside.Ticks - DateTime.MinValue.Ticks;
                if (room < step * TimeSpan.TicksPerMinute)
                {
                    while (skip(zone, inside)) inside = inside.AddMinutes(direction);
                    return inside;
                }

                outside = inside.AddTicks(direction * step * TimeSpan.TicksPerMinute);
                if (!skip(zone, outside)) break;

                inside = outside;
                step <<= 1;
            }

            while (step > 1)
            {
                var half = step >> 1;
                var middle = inside.AddTicks(direction * half * TimeSpan.TicksPerMinute);

                if (skip(zone, middle))
                {
                    inside = middle;
                    step -= half;
                }
                else
                {
                    outside = middle;
                    step = half;
                }
            }

            return outside;
        }
    }
}
