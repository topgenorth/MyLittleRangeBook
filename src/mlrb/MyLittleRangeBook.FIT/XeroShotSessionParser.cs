using CommunityToolkit.HighPerformance;
using Dynastream.Fit;
using FluentResults;
using MyLittleRangeBook.FIT.Model;
using DynastreamFile = Dynastream.Fit.File;
using File = System.IO.File;


namespace MyLittleRangeBook.FIT
{
    /// <summary>
    ///     Will decode a byte stream from a Xero C1 FIT file into a ShotSession.
    /// </summary>
    public class XeroShotSessionParser : IXeroShotSessionParser
    {
        internal const int         EXPECTED_FILE_TYPE = 54; // TODO [TO20260414] Change the name to a FITMessageType

        readonly ILogger _logger;

        public XeroShotSessionParser(ILogger logger) => _logger = logger.ForContext<XeroShotSessionParser>();

        /// <summary>
        ///     Decodes a FIT file into a ShotSession.
        /// </summary>
        /// <param name="filePath"></param>
        /// <param name="cancellationToken"></param>
        /// <returns></returns>
        public async Task<Result<ShotSession>> DecodeFITFileAsync(string filePath, CancellationToken cancellationToken)
        {
            Result<ShotSession> result;
            try
            {
                result = (await filePath.LoadFileBytesAsync(cancellationToken))
                   .Bind(bytesFromFitFile =>
                         {
                             // TODO [TO20260405] Refactor this to get rid of the dependency on CommunityToolkit.HighPerformance
                             using Stream stream = bytesFromFitFile.AsStream();
                             _logger.Verbose("Loaded {bytes} bytes.", bytesFromFitFile.Length);

                             return Decode(stream);
                         });
            }
            catch (Exception e)
            {
                _logger.Error(e, "Failed to parse FIT file at {filePath}", filePath);
                result = Result.Fail(new FailedToParseFitFileError().CausedBy(e));
            }

            return result;
        }

        public Result<ShotSession> Decode(Stream input) => Decode(input, null);

        public Result<ShotSession> Decode(Stream input, ILogger? logger)
        {
            ShotSession? shotSession = null;

            Decode decoder = new();
            // Check that this is a FIT file
            if (!decoder.IsFIT(input))
            {
                return Result.Fail(new UnsupportedFitFileTypeError(EXPECTED_FILE_TYPE));
            }

            MesgBroadcaster msgBroadcaster = new();

            msgBroadcaster.FileIdMesgEvent += (_, e) => shotSession = OnFileIdMsg(shotSession, e);

            msgBroadcaster.DeviceInfoMesgEvent += (_, e) => shotSession = OnDeviceInfoMsg(shotSession, e);
            decoder.MesgEvent                  += msgBroadcaster.OnMesg;

            msgBroadcaster.RecordMesgEvent            += OnRecordMsg;
            msgBroadcaster.ChronoShotDataMesgEvent    += (_, e) => OnChronoShotMsg(shotSession, e);
            msgBroadcaster.ChronoShotSessionMesgEvent += (_, e) => OnChronoShotSessionMsg(shotSession, e);

            LogContentsOfMessages(msgBroadcaster, logger);

            try
            {
                if (decoder.Read(input))
                {
                    return shotSession is null
                               ? Result.Fail(new FailedToParseFitFileError())
                               : Result.Ok(shotSession);
                }
            }
            catch (Exception e)
            {
                _logger.Error(e, "Failed to parse FIT bytes");

                return Result.Fail(new FailedToParseFitFileError().CausedBy(e));
            }

            return Result.Fail("Could not parse the file");
        }

        void LogContentsOfMessages(MesgBroadcaster msgBroadcaster, ILogger? logger)
        {
            if (logger is null)
            {
                // [TO20260423] No custom logging required.
                return;
            }

            msgBroadcaster.DeviceInfoMesgEvent += (_, e) =>
                                                  {
                                                      DeviceInfoMesg? msg = (DeviceInfoMesg)e.mesg;
                                                      _logger.Verbose("OnDeviceInfoMsg: {deviceInfo}", msg);
                                                      foreach (Field? field in msg.Fields)
                                                      {
                                                          _logger.Verbose("  Field: {field}, {fieldType}", field.Name,
                                                                          field.Type);
                                                      }
                                                  };

            msgBroadcaster.FileIdMesgEvent += (_, e) =>
                                              {
                                                  FileIdMesg? msg = (FileIdMesg)e.mesg;
                                                  logger.Verbose("OnFileIdMsg: {fileIdMsg}", msg);
                                                  foreach (Field? field in msg.Fields)
                                                  {
                                                      logger.Verbose("  Field: {field}, {fieldType}", field.Name,
                                                                     field.Type);
                                                  }
                                              };

            msgBroadcaster.ChronoShotDataMesgEvent += (_, e) =>
                                                      {
                                                          ChronoShotDataMesg? msg = (ChronoShotDataMesg)e.mesg;
                                                          _logger.Verbose("OnChronoShotMsg: {chronoShotMsg}", msg);
                                                          foreach (Field? field in msg.Fields)
                                                          {
                                                              _logger.Verbose("  Field: {field}, {fieldType}",
                                                                              field.Name, field.Type);
                                                          }
                                                      };

            msgBroadcaster.ChronoShotSessionMesgEvent += (_, e) =>
                                                         {
                                                             ChronoShotSessionMesg? msg = (ChronoShotSessionMesg)e.mesg;
                                                             logger?.Verbose("OnChronoShotSessionMsg: {shotSessionMsg}",
                                                                             msg);
                                                             foreach (Field? field in msg.Fields)
                                                             {
                                                                 logger?.Verbose("  Field: {field}, {fieldType}",
                                                                     field.Name, field.Type);
                                                             }
                                                         };

            msgBroadcaster.ActivityMesgEvent += (_, e) =>
                                                {
                                                    ActivityMesg? msg = (ActivityMesg)e.mesg;
                                                    logger?.Verbose("OnActivityMsg: {activityMsg}", msg);
                                                    foreach (Field? field in msg.Fields)
                                                    {
                                                        logger?.Verbose("  Field: {field}, {fieldType}", field.Name,
                                                                        field.Type);
                                                    }
                                                };
            msgBroadcaster.DeveloperDataIdMesgEvent += (_, e) =>
                                                       {
                                                           DeveloperDataIdMesg? msg = (DeveloperDataIdMesg)e.mesg;
                                                           logger?.Verbose("OnDeveloperDataIdMsg: {developerDataIdMsg}",
                                                                           msg);
                                                           foreach (Field? field in msg.Fields)
                                                           {
                                                               logger?.Verbose("  Field: {field}, {fieldType}",
                                                                               field.Name, field.Type);
                                                           }
                                                       };

            msgBroadcaster.ConnectivityMesgEvent += (_, e) =>
                                                    {
                                                        ConnectivityMesg? msg = (ConnectivityMesg)e.mesg;
                                                        logger?.Verbose("OnConnectivityMsg: {connectivityMsg}", msg);
                                                        foreach (Field? field in msg.Fields)
                                                        {
                                                            logger?.Verbose("  Field: {field}, {fieldType}", field.Name,
                                                                            field.Type);
                                                        }
                                                    };
        }


        ILogger CreateFileLogger(string fitFile)
        {
            string logFilePath = Path.ChangeExtension(fitFile, ".txt");

            if (File.Exists(logFilePath))
            {
                File.Delete(logFilePath);
            }

            return new LoggerConfiguration()
                  .MinimumLevel.Verbose()
                  .WriteTo.File(logFilePath)
                  .CreateLogger();
        }


        /// <summary>
        ///     Will log the contents of the FIT file to text.
        /// </summary>
        /// <param name="fitFile"></param>
        /// <param name="cancellationToken"></param>
        /// <returns></returns>
        public async Task<Result<ShotSession>> ExploreFitFileAsync(string fitFile, CancellationToken cancellationToken)
        {
            ILogger             logger = CreateFileLogger(fitFile);
            Result<ShotSession> result;
            try
            {
                result = (await fitFile.LoadFileBytesAsync(cancellationToken))
                   .Bind(bytesFromFitFile =>
                         {
                             // TODO [TO20260405] Refactor this to get rid of the dependency on CommunityToolkit.HighPerformance
                             using Stream stream = bytesFromFitFile.AsStream();
                             _logger.Verbose("Loaded {bytes} bytes.", bytesFromFitFile.Length);

                             return Decode(stream, logger);
                         });
            }
            catch (Exception e)
            {
                _logger.Error(e, "Failed to parse FIT file at {filePath}", fitFile);
                result = Result.Fail(new FailedToParseFitFileError().CausedBy(e));
            }

            return result;
        }


        void OnChronoShotSessionMsg(ShotSession? shotSession, MesgEventArgs e)
        {
            ChronoShotSessionMesg? msg = (ChronoShotSessionMesg)e.mesg;
            ShotSession session = shotSession!;

            session.DateTimeUtc = msg.GetTimestampUtc();

            session.ProjectileWeight = Convert.ToInt32(msg.GetGrainWeight() ?? 0f);
            session.ProjectileType   = msg.GetProjectileType().ToString() ?? "Unknown";
            session.AverageSpeed     = Convert.ToInt32(msg.GetAvgSpeed() ?? 0f);
            session.MaxSpeed         = Convert.ToInt32(msg.GetMaxSpeed() ?? 0f);
            session.MinSpeed         = Convert.ToInt32(msg.GetMinSpeed() ?? 0f);
            session.StandardDeviation = msg.GetStandardDeviation() ?? 0f;
            session.ExtremeSpread    = session.MaxSpeed - session.MinSpeed;
        }

        void OnChronoShotMsg(ShotSession? shotSession, MesgEventArgs e)
        {
            ChronoShotDataMesg? msg = (ChronoShotDataMesg)e.mesg;
            ShotSession session = shotSession!;

            Shot shot = new()
                        {
                            ShotNumber  = (int)msg.GetShotNum()!,
                            DateTimeUtc = msg.GetTimestampUtc(),
                            Speed       = new ShotSpeed(msg.GetShotSpeed() ?? 0f),
                        };
            session.AddShot(shot);
        }

        void OnRecordMsg(object sender, MesgEventArgs e)
        {
            RecordMesg? msg = (RecordMesg)e.mesg;
            _logger.Verbose("OnRecordMsg: {onRecordMsg}", msg);
            foreach (Field? field in msg.Fields)
            {
                _logger.Verbose("  Field: {field}, {fieldType}", field.Name, field.Type);
            }
        }

        ShotSession OnFileIdMsg(ShotSession? shotSession, MesgEventArgs e)
        {
            FileIdMesg?     fileIdMesg = (FileIdMesg)e.mesg;
            DynastreamFile? fitType    = fileIdMesg.GetType();

            if (EXPECTED_FILE_TYPE != (int)fitType!)
            {
                throw new Exception($"Expected FIT File type {EXPECTED_FILE_TYPE}, received {fitType}.");
            }

            shotSession              ??= new ShotSession(fileIdMesg);
            shotSession.SerialNumber =   fileIdMesg.GetSerialNumber() ?? 0;
            shotSession.TimeCreated  =   fileIdMesg.GetTimeCreatedUtc();
            shotSession.Product      =   fileIdMesg.GetProduct();
            shotSession.Manufacturer =   fileIdMesg.GetManufacturer();
            shotSession.Type         =   (byte)fitType;

            return shotSession;
        }

        ShotSession OnDeviceInfoMsg(ShotSession? shotSession, MesgEventArgs e)
        {
            DeviceInfoMesg? msg = (DeviceInfoMesg)e.mesg;

            shotSession                 ??= new ShotSession(msg);
            shotSession.SoftwareVersion =   msg.GetSoftwareVersion().ToString() ?? "Unknown";

            return shotSession;
        }
    }
}