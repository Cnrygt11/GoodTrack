import useVerificationResult from '../../hooks/useVerificationResult';
import AuthShell from './AuthShell';
import LoginForm from './LoginForm';
import RegisterForm from './RegisterForm';

interface AuthPageProps {
  mode: 'login' | 'register';
}

export default function AuthPage({ mode }: AuthPageProps) {
  useVerificationResult();
  return <AuthShell>{mode === 'login' ? <LoginForm /> : <RegisterForm />}</AuthShell>;
}
