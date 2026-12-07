import { useState } from 'react';
import { Text, View } from 'react-native';
import { Controller, useForm } from 'react-hook-form';
import { z } from 'zod';
import ArrowRight from 'lucide-react-native/icons/arrow-right';
import { Credentials, errorMessage, signIn } from './api';
import { font, usePreferences, useUi } from './preferences';
import { Body, BrandMark, Button, Card, ErrorText, Field, Heading, Hero, Screen, ThemeToggle, layout } from './ui';
import type { Message } from './localization';

const loginSchema = z.object({
  organization: z.string().trim().max(48).regex(/^[a-z\d]+(?:-[a-z\d]+)*$/i),
  login: z.string().trim().max(64).regex(/^[a-z\d]+(?:[._-][a-z\d]+)*$/i),
  password: z.string().min(1).max(128),
});

export function SignIn() {
  const { t, color } = useUi();
  const language = usePreferences(state => state.language);
  const setLanguage = usePreferences(state => state.setLanguage);
  const [message, setMessage] = useState<Message>();
  const { control, handleSubmit, formState } = useForm<Credentials>({
    defaultValues: { organization: '', login: '', password: '' },
  });
  const submit = handleSubmit(async values => {
    setMessage(undefined);
    const result = loginSchema.safeParse(values);
    if (!result.success) {
      setMessage('invalidLogin');
      return;
    }
    try {
      await signIn(result.data);
    } catch (error) {
      setMessage(errorMessage(error, true));
    }
  });
  return <Screen>
    <View style={[layout.between, { marginTop: 4 }]}>
      <Button compact quiet label={language === 'en' ? t.tamil : t.english}
        action={() => void setLanguage(language === 'en' ? 'ta' : 'en').catch(() => setMessage('genericError'))} />
      <ThemeToggle />
    </View>
    <Hero>
      <View style={{ paddingTop: 8, paddingBottom: 6, paddingRight: 96, gap: 10 }}>
        <BrandMark size={44} onBanner />
        <Text style={{ color: color.onBanner, fontFamily: font.display, fontSize: 34, lineHeight: 42 }}>{t.brand}</Text>
        <Text style={{ color: color.bannerMuted, fontSize: 13, fontWeight: '700', letterSpacing: 0.6 }}>{t.company}</Text>
      </View>
    </Hero>
    <View style={{ gap: 6, marginTop: 4 }}>
      <Heading>{t.welcome}</Heading>
      <Body>{t.welcomeDetail}</Body>
    </View>
    <Card>
      {(['organization', 'login', 'password'] as const).map(name =>
        <Controller key={name} control={control} name={name} render={({ field }) =>
          <Field label={t[name]} autoCapitalize="none" autoCorrect={false} secureTextEntry={name === 'password'}
            autoComplete={name === 'password' ? 'current-password' : name === 'login' ? 'username' : 'off'}
            onBlur={field.onBlur} onChangeText={field.onChange} value={field.value} ref={field.ref} />
        } />
      )}
      {message ? <ErrorText>{t[message]}</ErrorText> : null}
      <Button label={t.signIn} action={() => void submit()} busy={formState.isSubmitting}
        icon={<ArrowRight color={color.onPrimary} size={19} />} />
    </Card>
  </Screen>;
}
