import { MapPin } from 'lucide-react';
import { useSettings } from '../../context/SettingsContext';
import { translateUserName } from '../../services/translations';
import type { UserProfile } from '../../types/api';
import { categoryLabel, toProvinceName } from '../../utils/profileValues';
import ManufacturerGallery from './ManufacturerGallery';

interface ManufacturerCardProps {
  manufacturer: UserProfile;
  onZoom: (image: string) => void;
}

export default function ManufacturerCard({ manufacturer, onZoom }: ManufacturerCardProps) {
  const { t, language } = useSettings();
  const { firstName, lastName, phoneNumber, city, bio, keywords, galleryCount } = manufacturer;
  const name = translateUserName(firstName, language);
  const picture = manufacturer.profileThumbnail || manufacturer.profilePicture;

  return (
    <div className="card mfr-card">
      <div className="mfr-card-header">
        {picture ? (
          <button
            type="button"
            className="mfr-avatar"
            onClick={() => onZoom(picture)}
            title={t('zoomImage')}
          >
            <img src={picture} alt={manufacturer.username} />
          </button>
        ) : (
          <div className="mfr-avatar">
            <span className="mfr-avatar-initials">
              {name.charAt(0).toUpperCase()}
              {lastName.charAt(0).toUpperCase()}
            </span>
          </div>
        )}
        <div className="mfr-name-block">
          <strong className="mfr-fullname">
            {name} {lastName}
          </strong>
          <span className="mfr-handle">{phoneNumber || t('noPhoneNumber')}</span>
        </div>
      </div>

      {city && (
        <span className="mfr-city-badge">
          <MapPin size={11} />
          {toProvinceName(city)}
        </span>
      )}

      <p className={bio ? 'mfr-bio' : 'mfr-bio mfr-bio--empty'} title={bio}>
        {bio || t('noIntroText')}
      </p>

      {keywords.length > 0 && (
        <div className="mfr-keywords">
          {keywords.map((keyword) => (
            <span key={keyword} className="mfr-keyword-chip">
              {categoryLabel(keyword, t)}
            </span>
          ))}
        </div>
      )}

      {manufacturer.id && Boolean(galleryCount) && (
        <ManufacturerGallery
          manufacturerId={manufacturer.id}
          count={galleryCount ?? 0}
          onZoom={onZoom}
        />
      )}
    </div>
  );
}
