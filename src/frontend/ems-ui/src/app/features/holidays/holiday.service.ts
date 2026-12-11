import { HttpParams } from '@angular/common/http';
import { Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { ApiService } from '../../core/services/api.service';

export interface Holiday {
  id: string;
  name: string;
  date: string;
  isRecurringAnnually: boolean;
  description: string | null;
}

export interface CreateHoliday {
  name: string;
  date: string;
  isRecurringAnnually: boolean;
  description: string | null;
}

export function matchesHolidayDate(dateStr: string, holiday: Holiday): boolean {
  const holidayDateStr = holiday.date.slice(0, 10);
  if (holidayDateStr === dateStr) {
    return true;
  }
  return holiday.isRecurringAnnually && holidayDateStr.slice(5) === dateStr.slice(5);
}

export function countWorkingDaysExcludingHolidays(
  startDateStr: string,
  endDateStr: string,
  holidays: Holiday[],
): number {
  if (!startDateStr || !endDateStr || endDateStr < startDateStr) {
    return 0;
  }

  const [sy, sm, sd] = startDateStr.slice(0, 10).split('-').map(Number);
  const [ey, em, ed] = endDateStr.slice(0, 10).split('-').map(Number);
  if (!sy || !sm || !sd || !ey || !em || !ed) {
    return 0;
  }

  const cursor = new Date(Date.UTC(sy, sm - 1, sd));
  const end = new Date(Date.UTC(ey, em - 1, ed));

  let workingDays = 0;
  while (cursor <= end) {
    const dayOfWeek = cursor.getUTCDay();
    if (dayOfWeek !== 0 && dayOfWeek !== 6) {
      const yyyy = cursor.getUTCFullYear();
      const mm = String(cursor.getUTCMonth() + 1).padStart(2, '0');
      const dd = String(cursor.getUTCDate()).padStart(2, '0');
      const iso = `${yyyy}-${mm}-${dd}`;
      if (!holidays.some((h) => matchesHolidayDate(iso, h))) {
        workingDays++;
      }
    }
    cursor.setUTCDate(cursor.getUTCDate() + 1);
  }

  return workingDays;
}

@Injectable({
  providedIn: 'root',
})
export class HolidayService {
  private readonly endpoint = 'api/Holidays';

  constructor(private api: ApiService) {}

  getHolidays(year?: number): Observable<Holiday[]> {
    let params = new HttpParams();
    if (year) {
      params = params.set('year', String(year));
    }
    return this.api.get<Holiday[]>(this.endpoint, params);
  }

  createHoliday(payload: CreateHoliday): Observable<Holiday> {
    return this.api.post<Holiday>(this.endpoint, payload);
  }

  deleteHoliday(id: string): Observable<void> {
    return this.api.delete(`${this.endpoint}/${id}`);
  }
}
