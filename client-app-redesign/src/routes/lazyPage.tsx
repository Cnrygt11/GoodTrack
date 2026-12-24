import { type ComponentType, lazy, Suspense } from 'react';
import PageLoadBoundary from '../components/common/PageLoadBoundary';
import PageLoading from '../components/common/PageLoading';
import { recoverFromMissingFile } from '../utils/pageFiles';

/**
 * Sayfanın kodunu ilk açıldığında indirir. İndirilirken yükleniyor yazısı, indirilemezse yenileme
 * düğmesi gösterilir; uygulamanın geri kalanı açık kalır.
 */
export default function lazyPage<Props extends object>(
  load: () => Promise<{ default: ComponentType<Props> }>,
) {
  const Page = lazy(() => load().catch(recoverFromMissingFile)) as ComponentType<Props>;

  return function LazyPage(props: Props) {
    return (
      <PageLoadBoundary>
        <Suspense fallback={<PageLoading />}>
          <Page {...props} />
        </Suspense>
      </PageLoadBoundary>
    );
  };
}
