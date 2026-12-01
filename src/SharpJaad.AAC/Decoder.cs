using SharpJaad.AAC.Filterbank;
using SharpJaad.AAC.Syntax;
using SharpJaad.AAC.Transport;
using System;
using System.ComponentModel;

namespace SharpJaad.AAC
{
    /// <summary>
    /// AAC Decoder ported from JAAD: https://sourceforge.net/projects/jaadec/
    /// </summary>
    public class Decoder
    {
        /*
        static Decoder()
		{
			foreach (Handler h in LOGGER.getHandlers())
			{
				LOGGER.removeHandler(h);
			}
			LOGGER.setLevel(Level.WARNING);

			ConsoleHandler h = new ConsoleHandler();
			h.setLevel(Level.ALL);
			LOGGER.addHandler(h);
		}
		*/

        private DecoderConfig _config;
        private SyntacticElements _syntacticElements;
        private FilterBank _filterBank;
        private BitStream _input;
        private ADIFHeader _adifHeader;

        // 6144 bits per channel (ISO/IEC 14496-3, 4.5.3.1) for up to 8 channels
        private const int MAX_FRAME_BYTES = 6144 / 8 * 8;

        /// <summary>
        /// The methods returns true, if a profile is supported by the decoder.
        /// </summary>
        /// <param name="profile">An AAC profile.</param>
        /// <returns>true if the specified profile can be decoded</returns>
        public static bool CanDecode(Profile profile)
        {
            return profile.IsDecodingSupported();
        }

        /// <summary>
        /// Initializes the decoder with a MP4 decoder specific info. After this the MP4 frames can be passed to the decodeFrame(byte[], SampleBuffer) method to decode them.
        /// </summary>
        /// <param name="decoderSpecificInfo">A byte array containing the decoder specific info from an MP4 container.</param>
        /// <exception cref="InvalidEnumArgumentException"></exception>
        /// <exception cref="AACException">If the specified profile is not supported.</exception>
        public Decoder(byte[] decoderSpecificInfo)
        {
            _config = DecoderConfig.ParseMP4DecoderSpecificInfo(decoderSpecificInfo);
            if (_config == null) throw new InvalidEnumArgumentException("illegal MP4 decoder specific info");

            if (!CanDecode(_config.GetProfile())) throw new AACException("unsupported profile: " + _config.GetProfile());

            _syntacticElements = new SyntacticElements(_config);
            _filterBank = new FilterBank(_config.IsSmallFrameUsed(), _config.GetChannelCount());

            _input = new BitStream();
            _input.EnsureCapacity(MAX_FRAME_BYTES);

            //LOGGER.log(Level.FINE, "profile: {0}", config.getProfile());
            //LOGGER.log(Level.FINE, "sf: {0}", config.getSampleFrequency().getFrequency());
            //LOGGER.log(Level.FINE, "channels: {0}", config.getChannelConfiguration().getDescription());
        }

        public Decoder(DecoderConfig cfg)
        {
            _config = cfg ?? throw new InvalidEnumArgumentException("illegal MP4 decoder specific info");

            if (!CanDecode(_config.GetProfile())) throw new AACException("unsupported profile: " + _config.GetProfile());

            _syntacticElements = new SyntacticElements(_config);
            _filterBank = new FilterBank(_config.IsSmallFrameUsed(), _config.GetChannelCount());

            _input = new BitStream();
            _input.EnsureCapacity(MAX_FRAME_BYTES);

            //LOGGER.log(Level.FINE, "profile: {0}", config.getProfile());
            //LOGGER.log(Level.FINE, "sf: {0}", config.getSampleFrequency().getFrequency());
            //LOGGER.log(Level.FINE, "channels: {0}", config.getChannelConfiguration().getDescription());
        }

        public DecoderConfig GetConfig()
        {
            return _config;
        }

        /// <summary>
        /// Decodes one frame of AAC data in frame mode and returns the raw PCM.
        /// </summary>
        /// <param name="frame">The AAC frame.</param>
        /// <param name="buffer">A buffer to hold the decoded PCM data.</param>
		/// <exception cref="AACException">if decoding fails</exception>
        public void DecodeFrame(byte[] frame, SampleBuffer buffer)
        {
            if (frame != null) _input.SetData(frame);
            DecodeToEnd(buffer);
        }

        /// <summary>
        /// Decodes one frame of AAC data of a part of a buffer - of frames of a pooled buffer, of no array of each - and returns the raw PCM.
        /// </summary>
        /// <param name="frame">The buffer the AAC frame is of.</param>
        /// <param name="offset">Where in it the frame starts.</param>
        /// <param name="count">The frame's length.</param>
        /// <param name="buffer">A buffer to hold the decoded PCM data.</param>
        /// <exception cref="AACException">if decoding fails</exception>
        public void DecodeFrame(byte[] frame, int offset, int count, SampleBuffer buffer)
        {
            _input.SetData(frame, offset, count);
            DecodeToEnd(buffer);
        }

        // of a frame's end reached early, no exception: the samples of what there was
        private void DecodeToEnd(SampleBuffer buffer)
        {
            try
            {
                Decode(buffer);
            }
            catch (AACException e)
            {
                if (!e.IsEndOfStream) 
                    throw;
                //else LOGGER.warning("unexpected end of frame");
            }
        }

        private void Decode(SampleBuffer buffer)
        {
            try
            {
                // inside the try: a frame too short for this check also yields no samples, not the previous ones
                if (ADIFHeader.IsPresent(_input))
                {
                    _adifHeader = ADIFHeader.ReadHeader(_input);
                    PCE pce = _adifHeader.GetFirstPCE();
                    _config.SetProfile(pce.GetProfile());
                    _config.SetSampleFrequency(pce.GetSampleFrequency());
                    _config.SetChannelCountFromPCE(pce);
                }

                if (!CanDecode(_config.GetProfile())) throw new AACException("unsupported profile: " + _config.GetProfile());

                _syntacticElements.StartNewFrame();


                //1: bitstream parsing and noiseless coding
                _syntacticElements.Decode(_input);
                //2: spectral processing
                _syntacticElements.Process(_filterBank);
                //3: send to output buffer
                _syntacticElements.SendToOutput(buffer);
            }
            catch (AACException)
            {
                buffer.SetData(Array.Empty<byte>(), 0, 0, 0, 0);
                throw;
            }
            catch (Exception e)
            {
                buffer.SetData(Array.Empty<byte>(), 0, 0, 0, 0);
                throw new AACException(e.Message, e);
            }
        }
    }
}
