import React from 'react';
import { DisplayControls, Wordmark } from '../common/Brand';

/** Giriş, kayıt ve şifre ekranlarının ortak çerçevesi. */
export default function AuthShell({ children }: { children: React.ReactNode }) {
  return (
    <div className="auth-page">
      <header className="auth-topbar">
        <Wordmark />
        <DisplayControls />
      </header>

      <main className="auth-content">
        {/* Telefonda gizlenir; `lazy` olduğu için orada hiç indirilmez. */}
        <img
          className="parcel"
          src="/checklist.webp"
          alt=""
          width="1254"
          height="1254"
          loading="lazy"
        />
        <div className="auth-panel">{children}</div>
      </main>

      <footer className="auth-page-footer">© {new Date().getFullYear()} GoodTrack</footer>
    </div>
  );
}
