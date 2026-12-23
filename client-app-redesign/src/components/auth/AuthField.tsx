import type { ReactNode } from 'react';

interface AuthFieldProps {
  /** Etiketin bağlandığı giriş alanının kimliği. */
  id: string;
  label: string;
  error?: string;
  /** Hata yokken gösterilen açıklama. */
  hint?: string;
  children: ReactNode;
}

/** Giriş ve kayıt formlarında etiket, alan ve altındaki hata veya açıklama. */
export default function AuthField({ id, label, error, hint, children }: AuthFieldProps) {
  return (
    <div className="auth-field">
      <label htmlFor={id}>{label}</label>
      {children}
      {error && (
        <span className="auth-field-error" role="alert">
          {error}
        </span>
      )}
      {!error && hint && <span className="auth-field-hint">{hint}</span>}
    </div>
  );
}
