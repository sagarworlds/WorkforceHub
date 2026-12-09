import { Injectable, signal } from '@angular/core';

export interface ToastMessage {
  id: number;
  type: 'success' | 'error' | 'info';
  text: string;
}

@Injectable({
  providedIn: 'root'
})
export class ToastService {
  private nextId = 1;
  readonly toasts = signal<ToastMessage[]>([]);

  showSuccess(text: string): void {
    this.addToast('success', text);
  }

  showError(text: string): void {
    this.addToast('error', text, 5500);
  }

  showInfo(text: string): void {
    this.addToast('info', text);
  }

  dismiss(id: number): void {
    this.toasts.update(list => list.filter(t => t.id !== id));
  }

  private addToast(type: ToastMessage['type'], text: string, durationMs = 4000): void {
    const id = this.nextId++;
    this.toasts.update(list => [...list, { id, type, text }]);
    setTimeout(() => this.dismiss(id), durationMs);
  }
}
