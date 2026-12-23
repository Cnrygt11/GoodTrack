import { useState } from 'react';
import { ArrowLeft, Globe, Image as ImageIcon, Mail, MapPin, Phone } from 'lucide-react';
import { useParams } from 'react-router-dom';
import { useSettings } from '../../context/SettingsContext';
import useGoBack from '../../hooks/useGoBack';
import useUserProfileDetail from '../../hooks/useUserProfileDetail';
import type { UserProfile } from '../../types/api';
import { ROLES } from '../../utils/constants';
import { categoryLabel, toProvinceName, toShowcaseImages } from '../../utils/profileValues';
import DataStatus from '../common/DataStatus';
import Lightbox from '../ui/Lightbox';

/** Bağlantılı satıcının veya üreticinin iletişim bilgileri ve vitrini. */
export default function UserProfileDetailPage() {
  const { t } = useSettings();
  const { username = '' } = useParams<{ username: string }>();
  const { profile, state } = useUserProfileDetail(username);
  const goBack = useGoBack();

  return (
    <div className="profile-detail-container">
      <button type="button" onClick={goBack} className="btn-back profile-detail-back-btn">
        <ArrowLeft size={14} />
        {t('goBack')}
      </button>
      <DataStatus state={state}>{profile && <ProfileDetail profile={profile} />}</DataStatus>
    </div>
  );
}

function ProfileDetail({ profile }: { profile: UserProfile }) {
  const { t } = useSettings();
  const [zoomedImage, setZoomedImage] = useState<string | null>(null);
  const isMfr = profile.role === ROLES.MFR;
  const fullName = [profile.firstName, profile.lastName].filter(Boolean).join(' ');
  const location = [profile.address, profile.city && toProvinceName(profile.city)]
    .filter(Boolean)
    .join(', ');
  const keywords = profile.keywords ?? [];
  const images = toShowcaseImages(profile.productImages ?? [], 'gallery');

  return (
    <>
      <div className={`card profile-detail-card role-${profile.role}`}>
        <div className="profile-detail-banner" />
        <div className="profile-detail-body">
          <div className="profile-detail-header-row">
            {profile.profilePicture ? (
              <button
                type="button"
                className="profile-detail-avatar"
                onClick={() => setZoomedImage(profile.profilePicture)}
                title={t('zoomImage')}
              >
                <img src={profile.profilePicture} alt={profile.username} />
              </button>
            ) : (
              <div className="profile-detail-avatar">
                {profile.username.substring(0, 2).toUpperCase()}
              </div>
            )}
            <span className={`badge-role ${profile.role}`}>{t(isMfr ? 'mfr' : 'seller')}</span>
          </div>

          <h1 className="profile-detail-name">{fullName || profile.username}</h1>
          <p className="profile-detail-username">@{profile.username}</p>
          {profile.bio && <p className="profile-detail-bio">{profile.bio}</p>}

          <div className="profile-detail-info-grid">
            <div className="profile-detail-info-item">
              <Mail size={16} />
              <span>{profile.email}</span>
            </div>
            <div className="profile-detail-info-item">
              <Phone size={16} />
              <span>{profile.phoneNumber || t('notSpecified')}</span>
            </div>
            <div className="profile-detail-info-item">
              <MapPin size={16} />
              <span>{location || t('notSpecified')}</span>
            </div>
          </div>
        </div>
      </div>

      {keywords.length > 0 && (
        <div className={`profile-detail-section-card card role-${profile.role}`}>
          <h3 className="profile-detail-section-title">
            <Globe size={18} />
            {t('specialtiesKeywords')}
          </h3>
          <div className="profile-detail-tags-list">
            {keywords.map((keyword) => (
              <span key={keyword} className="profile-detail-tag">
                #{categoryLabel(keyword, t)}
              </span>
            ))}
          </div>
        </div>
      )}

      {images.length > 0 && (
        <div className={`profile-detail-section-card card role-${profile.role}`}>
          <h3 className="profile-detail-section-title">
            <ImageIcon size={18} />
            {t('productShowcaseGallery')}
          </h3>
          <div className="profile-detail-gallery-grid">
            {images.map((image, index) => (
              <button
                key={image.id}
                type="button"
                onClick={() => setZoomedImage(image.src)}
                className="profile-detail-gallery-item"
                title={t('zoomImage')}
              >
                <img src={image.src} alt={`${t('productGalleryLabel')} ${index + 1}`} />
              </button>
            ))}
          </div>
        </div>
      )}

      <Lightbox
        isOpen={zoomedImage !== null}
        src={zoomedImage}
        onClose={() => setZoomedImage(null)}
      />
    </>
  );
}
