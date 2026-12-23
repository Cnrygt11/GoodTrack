import { useEffect } from 'react';
import { translations, type Language } from '../services/translations';

type FormField = HTMLInputElement | HTMLSelectElement | HTMLTextAreaElement;

function isFormField(target: unknown): target is FormField {
  return (
    target instanceof HTMLInputElement ||
    target instanceof HTMLSelectElement ||
    target instanceof HTMLTextAreaElement
  );
}

/**
 * Tarayıcının form uyarıları ("Lütfen bu alanı doldurun") uygulamanın değil tarayıcının
 * dilinde çıkar; bu hook metinleri seçili dile çevirir.
 */
export function useLocalizedValidation(language: Language) {
  useEffect(() => {
    const texts = translations[language];

    const localize = (e: Event) => {
      const field = e.target;
      if (!isFormField(field)) return;
      if (field.validity.valueMissing) {
        field.setCustomValidity(
          field instanceof HTMLSelectElement ? texts.validationSelect : texts.validationRequired,
        );
      } else if (field.validity.typeMismatch && field.type === 'email') {
        field.setCustomValidity(texts.validationEmail);
      } else {
        field.setCustomValidity(texts.validationInvalid);
      }
    };

    const clearField = (e: Event) => {
      if (isFormField(e.target)) e.target.setCustomValidity('');
    };

    // Değer kodla da değişebilir (örn. "test kartını doldur"); eski uyarı gönderimi engellemesin
    // diye her gönderim tıklamasında (Enter dahil) form baştan denetlenir.
    const clearForm = (e: Event) => {
      const button = e.target instanceof Element ? e.target.closest('button, input') : null;
      if (!(button instanceof HTMLButtonElement || button instanceof HTMLInputElement)) return;
      if (button.type !== 'submit' || !button.form) return;
      for (const field of button.form.elements) {
        if (isFormField(field)) field.setCustomValidity('');
      }
    };

    document.addEventListener('invalid', localize, true);
    document.addEventListener('input', clearField, true);
    document.addEventListener('click', clearForm, true);
    return () => {
      document.removeEventListener('invalid', localize, true);
      document.removeEventListener('input', clearField, true);
      document.removeEventListener('click', clearForm, true);
    };
  }, [language]);
}
