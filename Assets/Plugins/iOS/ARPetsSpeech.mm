#import <Speech/Speech.h>
#import <AVFoundation/AVFoundation.h>

extern "C" void UnitySendMessage(const char *, const char *, const char *);

static AVAudioEngine *engine;
static SFSpeechRecognizer *recognizer;
static SFSpeechAudioBufferRecognitionRequest *request;
static SFSpeechRecognitionTask *task;
static NSString *receiver;
static int activeId;
static BOOL hasTap;
static BOOL audioActive;

static void StopSpeech()
{
    activeId = 0;
    [engine stop];
    if (hasTap) [engine.inputNode removeTapOnBus:0];
    hasTap = NO;
    [request endAudio];
    [task cancel];
    task = nil;
    request = nil;
    engine = nil;
    recognizer = nil;
    receiver = nil;
    if (audioActive)
    {
        [AVAudioSession.sharedInstance setActive:NO
            withOptions:AVAudioSessionSetActiveOptionNotifyOthersOnDeactivation error:nullptr];
        audioActive = NO;
    }
}

static void FinishSpeech(int identifier, NSString *payload, BOOL failed)
{
    if (activeId != identifier) return;
    NSString *destination = receiver;
    NSString *response = [NSString stringWithFormat:@"%d|%@", identifier, payload];
    StopSpeech();
    UnitySendMessage(destination.UTF8String, failed ? "NativeSpeechError" : "NativeSpeechResult", response.UTF8String);
}

static void StartSpeech(int identifier)
{
    if (activeId != identifier) return;
    recognizer = [[SFSpeechRecognizer alloc] initWithLocale:[NSLocale localeWithLocaleIdentifier:@"fr-FR"]];
    if (!recognizer.isAvailable)
    {
        FinishSpeech(identifier, @"La reconnaissance vocale est indisponible. Utilisez « Lancer la balle ».", YES);
        return;
    }
    AVAudioSession *audio = AVAudioSession.sharedInstance;
    NSError *err = nil;
    if (![audio setCategory:AVAudioSessionCategoryPlayAndRecord mode:AVAudioSessionModeMeasurement
                  options:AVAudioSessionCategoryOptionDefaultToSpeaker error:&err] ||
        ![audio setActive:YES error:&err])
    {
        FinishSpeech(identifier, @"Le micro est indisponible.", YES);
        return;
    }
    audioActive = YES;
    engine = [AVAudioEngine new];
    request = [SFSpeechAudioBufferRecognitionRequest new];
    request.shouldReportPartialResults = YES;
    request.taskHint = SFSpeechRecognitionTaskHintConfirmation;
    request.contextualStrings = @[@"Ramène la balle", @"Rapporte la balle", @"Va chercher la balle"];
    if (recognizer.supportsOnDeviceRecognition) request.requiresOnDeviceRecognition = YES;
    AVAudioInputNode *input = engine.inputNode;
    AVAudioFormat *format = [input outputFormatForBus:0];
    if (format.sampleRate <= 0 || format.channelCount == 0)
    {
        FinishSpeech(identifier, @"Le micro est indisponible.", YES);
        return;
    }
    SFSpeechAudioBufferRecognitionRequest *capture = request;
    [input installTapOnBus:0 bufferSize:1024 format:format
                     block:^(AVAudioPCMBuffer *buffer, AVAudioTime *time) { [capture appendAudioPCMBuffer:buffer]; }];
    hasTap = YES;
    [engine prepare];
    if (![engine startAndReturnError:&err])
    {
        FinishSpeech(identifier, @"Le micro est indisponible.", YES);
        return;
    }
    __block NSString *latest = nil;
    task = [recognizer recognitionTaskWithRequest:request resultHandler:^(SFSpeechRecognitionResult *result, NSError *failure) {
        NSString *text = result.bestTranscription.formattedString;
        BOOL final = result.isFinal;
        dispatch_async(dispatch_get_main_queue(), ^{
            if (activeId != identifier) return;
            if (text.length) latest = text;
            if (final || failure)
                FinishSpeech(identifier, latest ?: @"Aucun ordre entendu. Réessayez.", latest.length == 0);
        });
    }];
    dispatch_after(dispatch_time(DISPATCH_TIME_NOW, 6 * NSEC_PER_SEC), dispatch_get_main_queue(), ^{
        if (activeId == identifier)
            FinishSpeech(identifier, latest ?: @"Aucun ordre entendu. Réessayez.", latest.length == 0);
    });
}

extern "C" void ARPetsListen(int identifier, const char *target)
{
    NSString *name = [NSString stringWithUTF8String:target];
    dispatch_async(dispatch_get_main_queue(), ^{
        StopSpeech();
        activeId = identifier;
        receiver = name;
        [SFSpeechRecognizer requestAuthorization:^(SFSpeechRecognizerAuthorizationStatus authorization) {
            dispatch_async(dispatch_get_main_queue(), ^{
                if (activeId != identifier) return;
                if (authorization != SFSpeechRecognizerAuthorizationStatusAuthorized)
                {
                    FinishSpeech(identifier, @"Autorisez la reconnaissance vocale dans les réglages.", YES);
                    return;
                }
                [AVAudioSession.sharedInstance requestRecordPermission:^(BOOL allowed) {
                    dispatch_async(dispatch_get_main_queue(), ^{
                        if (allowed) StartSpeech(identifier);
                        else FinishSpeech(identifier, @"Autorisez le micro pour donner un ordre vocal.", YES);
                    });
                }];
            });
        }];
    });
}

extern "C" void ARPetsStopListening()
{
    dispatch_async(dispatch_get_main_queue(), ^{ StopSpeech(); });
}
