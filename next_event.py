#!/usr/bin/env python3
"""
Оновлений скрипт для GNOME Calendar.
Показує поточну подію (якщо вона триває) або наступну найближчу.
"""

import sys
import datetime
import time
import gi

# Вимагаємо версії для стабільності
gi.require_version('ECal', '2.0')
gi.require_version('ICalGLib', '3.0')
gi.require_version('EDataServer', '1.2')

from gi.repository import ECal, ICalGLib, EDataServer, GLib


def get_next_event():
    try:
        registry = EDataServer.SourceRegistry.new_sync(None)
    except GLib.Error as e:
        return f"Помилка: {e}"
    
    sources = registry.list_sources(EDataServer.SOURCE_EXTENSION_CALENDAR)
    events = []
    
    now_ts = int(time.time())
    # Беремо діапазон +7 днів
    end_ts = now_ts + (7 * 24 * 60 * 60)
    now_naive = datetime.datetime.now()
    
    for source in sources:
        if not source.get_enabled():
            continue
        
        try:
            client = ECal.Client.connect_sync(source, ECal.ClientSourceType.EVENTS, 1, None)
        except:
            continue
        
        def callback(icomp, instance_start, instance_end, *args):
            try:
                # Пропускаємо події на весь день
                if hasattr(instance_start, 'is_date') and instance_start.is_date():
                    return True
                
                # Конвертація часу початку
                start_dt = None
                if hasattr(instance_start, 'get_year'):
                    start_dt = datetime.datetime(
                        instance_start.get_year(), instance_start.get_month(), instance_start.get_day(),
                        instance_start.get_hour(), instance_start.get_minute(), instance_start.get_second()
                    )
                elif isinstance(instance_start, int):
                    start_dt = datetime.datetime.fromtimestamp(instance_start)

                # Конвертація часу закінчення
                end_dt = None
                if hasattr(instance_end, 'get_year'):
                    end_dt = datetime.datetime(
                        instance_end.get_year(), instance_end.get_month(), instance_end.get_day(),
                        instance_end.get_hour(), instance_end.get_minute(), instance_end.get_second()
                    )
                elif isinstance(instance_end, int):
                    end_dt = datetime.datetime.fromtimestamp(instance_end)

                if not start_dt or not end_dt:
                    return True

                # --- ГОЛОВНА ЗМІНА ТУТ ---
                # Додаємо подію, якщо вона закінчується в майбутньому 
                # (це включає і ті, що тривають зараз, і ті, що почнуться потім)
                if end_dt > now_naive:
                    summary = icomp.get_summary()
                    summary_text = summary.get_value() if hasattr(summary, 'get_value') else str(summary)
                    
                    events.append({
                        'summary': summary_text,
                        'start_dt': start_dt,
                        'end_dt': end_dt
                    })
            except:
                pass
            return True
        
        try:
            client.generate_instances_sync(now_ts, end_ts, None, callback, None)
        except:
            continue
    
    if not events:
        return "Немає запланованих подій"
    
    # Сортуємо: спочатку ті, що почалися раніше
    events.sort(key=lambda x: x['start_dt'])
    
    next_evt = events[0]
    start_dt = next_evt['start_dt']
    end_dt = next_evt['end_dt']

    # Рахуємо різницю в днях між датами
    diff_days = (start_dt.date() - now_naive.date()).days

    if start_dt <= now_naive <= end_dt:
        day_str = "● ЗАРАЗ"
    elif diff_days == 0:
        day_str = "Сьогодні"
    elif diff_days == 1:
        day_str = "Завтра"
    elif diff_days == 2:
        day_str = "Післязавтра"
    else:
        day_str = start_dt.strftime('%d.%m')
    
    time_str = f"{start_dt.strftime('%H:%M')} - {end_dt.strftime('%H:%M')}"
    
    return f"{day_str} | {time_str} | {next_evt['summary']}"


if __name__ == "__main__":
    print(get_next_event())
