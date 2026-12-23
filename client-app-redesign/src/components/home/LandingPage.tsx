import { useState } from 'react';
import { Link } from 'react-router-dom';
import {
  ArrowDown,
  ArrowRight,
  ArrowUpRight,
  BellRing,
  Camera,
  Check,
  ClipboardList,
  CreditCard,
  Factory,
  LayoutGrid,
  Menu,
  PackageCheck,
  Plus,
  Store,
  X,
} from 'lucide-react';
import { ROUTES } from '../../constants/routes';
import { useSettings } from '../../context/SettingsContext';
import { DisplayControls, Wordmark } from '../common/Brand';

const navigation = [
  ['how-it-works', 'landingNavHow'],
  ['features', 'landingNavFeatures'],
  ['roles', 'landingNavRoles'],
  ['faq', 'landingNavFaq'],
] as const;

const highlights = [
  [Store, 'landingTrust1'],
  [PackageCheck, 'landingTrust2'],
  [Camera, 'landingTrust3'],
  [BellRing, 'landingTrust4'],
] as const;

const features = [
  [ClipboardList, 'Orders'],
  [Store, 'Etsy'],
  [LayoutGrid, 'Catalog'],
  [Camera, 'Defect'],
  [BellRing, 'Realtime'],
  [CreditCard, 'Plans'],
] as const;

function LandingHeader() {
  const { t } = useSettings();
  const [expanded, setExpanded] = useState(false);

  return (
    <header
      className="landing-header"
      onKeyDown={(event) => {
        if (event.key === 'Escape') setExpanded(false);
      }}
    >
      <div className="landing-width">
        <Wordmark />
        <button
          type="button"
          className="landing-menu"
          aria-label={t('landingMenu')}
          aria-expanded={expanded}
          aria-controls="landing-nav"
          onClick={() => setExpanded(!expanded)}
        >
          {expanded ? <X /> : <Menu />}
        </button>
        <nav id="landing-nav" className={expanded ? 'is-open' : ''}>
          {navigation.map(([id, label]) => (
            <a href={`#${id}`} key={id} onClick={() => setExpanded(false)}>
              {t(label)}
            </a>
          ))}
          <DisplayControls />
        </nav>
        <div className="landing-account">
          <Link to={ROUTES.login}>{t('landingLoginBtn')}</Link>
          <Link to={ROUTES.register} className="landing-register">
            {t('landingRegisterBtn')} <ArrowUpRight size={17} />
          </Link>
        </div>
      </div>
    </header>
  );
}

function StartLink() {
  const { t } = useSettings();
  return (
    <Link to={ROUTES.register} className="landing-start">
      {t('landingGetStartedFree')} <ArrowRight size={21} strokeWidth={2.5} />
    </Link>
  );
}

export default function LandingPage() {
  const { t } = useSettings();

  return (
    <div className="landing-page">
      <LandingHeader />
      <main>
        <section className="landing-hero landing-width">
          <div>
            <h1>
              {t('landingHeroTitleA')}{' '}
              <span>
                {t('landingHeroTitleB')}
                <svg aria-hidden="true" viewBox="0 0 460 26" preserveAspectRatio="none">
                  <path d="M2 19Q150 -6 402 4Q463 7 457 15C456 18 444 14 418 14Q288 8 190 16Q108 19 47 25L51 21L5 25Z" />
                </svg>
              </span>
            </h1>
            <p>{t('landingHeroDesc')}</p>
            <div className="landing-actions">
              <StartLink />
              <a href="#how-it-works">
                <ArrowDown size={18} /> {t('landingNavHow')}
              </a>
            </div>
          </div>
          <img
            className="parcel"
            src="/parcel.webp"
            alt=""
            width="1402"
            height="1122"
            fetchPriority="high"
          />
        </section>

        <div className="landing-tape">
          <ul className="landing-width">
            {highlights.map(([Icon, label]) => (
              <li key={label}>
                <Icon size={26} strokeWidth={2.2} /> {t(label)}
              </li>
            ))}
          </ul>
        </div>

        <section id="how-it-works" className="landing-how landing-width">
          <h2>{t('landingNavHow')}</h2>
          <ol>
            {([1, 2, 3] as const).map((step) => (
              <li key={step}>
                <span aria-hidden="true">0{step}</span>
                <h3>{t(`landingStep${step}Title`)}</h3>
                <p>{t(`landingStep${step}Desc`)}</p>
              </li>
            ))}
          </ol>
        </section>

        <section id="features" className="landing-features landing-width">
          <div>
            <h2>{t('landingFeaturesTitle')}</h2>
            <img
              className="parcel"
              src="/checklist.webp"
              alt=""
              width="1254"
              height="1254"
              loading="lazy"
            />
          </div>
          <ul>
            {features.map(([Icon, feature]) => (
              <li key={feature}>
                <Icon size={25} />
                <div>
                  <h3>{t(`landingFeat${feature}Title`)}</h3>
                  <p>{t(`landingFeat${feature}Desc`)}</p>
                </div>
              </li>
            ))}
          </ul>
        </section>

        <section id="roles" className="landing-roles landing-width">
          <h2>{t('landingNavRoles')}</h2>
          <div className="landing-ticket">
            {(['Seller', 'Mfr'] as const).map((role) => (
              <article key={role}>
                {role === 'Seller' ? <Store size={38} /> : <Factory size={38} />}
                <h3>{t(`landingFor${role}s`)}</h3>
                <p>{t(`landingFor${role}sDesc`)}</p>
                <ul>
                  {([1, 2, 3] as const).map((point) => (
                    <li key={point}>
                      <Check size={19} /> {t(`landing${role}Feature${point}`)}
                    </li>
                  ))}
                </ul>
              </article>
            ))}
          </div>
        </section>

        <section id="faq" className="landing-faq landing-width">
          <h2>{t('landingFaqTitle')}</h2>
          <div>
            {([1, 2, 3, 4] as const).map((item) => (
              <details key={item}>
                <summary>
                  {t(`landingFaq${item}Q`)} <Plus size={22} />
                </summary>
                <p>{t(`landingFaq${item}A`)}</p>
              </details>
            ))}
          </div>
        </section>

        <section className="landing-cta">
          <div className="landing-width">
            <h2>{t('landingCtaTitle')}</h2>
            <StartLink />
          </div>
        </section>
      </main>
      <footer className="landing-width">
        <div>
          <Wordmark />
          <Link to="/privacy">{t('footerPrivacy')}</Link>
          <Link to="/terms">{t('footerTerms')}</Link>
        </div>
        <div>
          <span>
            © {new Date().getFullYear()} GoodTrack. {t('landingAllRightsReserved')}
          </span>
          <span>{t('etsyOfficialAttribution')}</span>
        </div>
      </footer>
    </div>
  );
}
