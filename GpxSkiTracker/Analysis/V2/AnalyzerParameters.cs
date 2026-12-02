namespace GpxSkiTracker.Analysis.V2
{
    /// <summary>
    /// Every threshold of analyzer V2 in one place (docs\analyzer\ANALYZER-V2-PLAN.md, chapter 5). The values are hypotheses
    /// to be tuned on real tracks; times are in seconds because the sampling differs (1 Hz on the phone, about 2 s in Slopes exports).
    /// </summary>
    public sealed class AnalyzerParameters
    {
        // point quality
        public double MaxAccuracyMeters = 60;
        public double WeakAccuracyMeters = 25;
        public double MaxJumpSpeedMps = 35;
        public int RecoveryGoodPoints = 5;

        // gaps
        public double GapSeconds = 4;
        public double StationaryGapMeters = 25;
        public double MaxBridgedGapSeconds = 60;
        public double NoDataGapSeconds = 60;
        public double NoDataGapMeters = 100;

        // dwell (standing)
        public double DwellRadiusMeters = 15;
        public double DwellMinSeconds = 20;
        // A stop must not move (steady walking or skinning at 0.5 m/s stays inside the 15 m circle for 60 s and was taken for standing):
        // the Doppler speed is low for most of its time, and when its position drifts faster than DwellMaxSpeedMps, the same slow
        // progress does not go on for DwellProgressSeconds before or after it. (Altitude is not used: Lumia altitude jumps 30-80 m.)
        public double DwellMaxSpeedMps = 0.35;
        public double DwellMaxDopplerMps = 0.6;
        public double DwellProgressSeconds = 60;

        // features and scores
        public double FeatureWindowHalfSeconds = 15;
        public double RateMinMetersPerMinute = 15;
        public double RateFullRunMetersPerMinute = 60;

        // smoothness of the speed (coefficient of variation) that counts for a lift: measured 0.02-0.07 on lifts and 0.1-0.3 on runs
        // with the Doppler speed; the speed from positions is much noisier (lifts 0.13, runs 0.21 on the Lumia track)
        public double SmoothMaxDoppler = 0.12;
        public double SmoothMaxPositional = 0.45;

        // shaking of the phone (spread of the acceleration over the feature window, g), measured on 30. 11. 2026 with the Lumia:
        // runs median 0.37 (p10 0.2), lifts 0.03 (p90 0.09); 0.12 separates 98 % of the runs from 95 % of the lifts
        public bool UseVibration = true;
        public double VibrationLiftMax = 0.06;      // calmer than this: full lift bonus
        public double VibrationRunMin = 0.12;       // more than this: shaking like a run
        public double VibrationNoLift = 0.25;       // shaking this much is not a ride on a lift
        public double VibrationNoRun = 0.04;        // this calm is not a run on snow

        // climbs on foot and skinning: 300-600 m/h is 5-10 m/min, under the noise of a 30 s window, so a longer window is used
        public double ClimbWindowHalfSeconds = 45;
        public double ClimbRateMinMetersPerMinute = 4;
        public double RateFullClimbMetersPerMinute = 10;
        public double ClimbMaxSpeedMps = 1.6;
        public double TentativeScore = 0.4;
        public double Hysteresis = 0.1;
        public double RunConfirmScore = 0.65, RunConfirmSeconds = 15;
        public double LiftConfirmScore = 0.60, LiftConfirmSeconds = 25;
        public double ClimbConfirmScore = 0.65, ClimbConfirmSeconds = 30;

        // runs
        public double PhantomRiseMeters = 7;
        public double PhantomPathMeters = 100;
        public double RunMinChordMeters = 100;
        public double RunMinSeconds = 20;

        // lifts
        public double LiftBottomMeters = 35;
        public double LiftBottomLooseMeters = 70;
        public double LiftTopMeters = 45;
        public double LiftAzimuthDegrees = 10;
        public double LiftLineToleranceMeters = 40;
        public double LiftEndSlackMeters = 120;   // the ride has to begin and end near its stations, not just pass them

        // a hole in the GPS on a lift (cabin) is bridged when both ends lie on the line of one lift and the progress along it fits a lift
        public double MaxLiftGapSeconds = 900;
        public double LiftGapMinSpeedMps = 0.8;
        public double LiftGapMaxSpeedMps = 9;

        // naming of runs
        public double RunCorridorMeters = 25;
        public double RunMinCoveredMeters = 150;
        public double RunMinCoveredFraction = 0.3;

        // context
        public double QueueRadiusMeters = 80;
        public double TopStopRadiusMeters = 80;
        public double PauseInsideRunMaxSeconds = 180;
        public double GlideMinSpeedMps = 2.5;

        // statistics
        public double MinStepMeters = 1;
        // distance: positions count once they are this far from the last counted one (steps under 1 m at 1 Hz are slow walking, not noise)
        public double OdometerStepMeters = 5;
        // a stop before a climb or after it in ski touring (skins on or off); longer is a pause
        public double TransitionMaxSeconds = 1200;
        public double MaxStepSeconds = 5;
        public double MaxSpeedDelayMeters = 100;
    }
}
