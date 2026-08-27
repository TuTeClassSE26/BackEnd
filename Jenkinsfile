pipeline {
    agent any

    options {
        skipDefaultCheckout(true)

        // VPS nhỏ: tránh nhiều build tranh tài nguyên
        disableConcurrentBuilds()

        timeout(time: 20, unit: 'MINUTES')

        timestamps()

        buildDiscarder(
            logRotator(
                numToKeepStr: '20',
                artifactNumToKeepStr: '10'
            )
        )
    }

    environment {
        APP_NAME = 'tuteclass-backend'
    }

    stages {

        // =====================================
        // 1. SOURCE
        // =====================================

        stage('Checkout') {
            steps {

                deleteDir()

                script {

                    def scmVars = checkout scm

                    env.CURRENT_BRANCH = (
                        scmVars.GIT_BRANCH ?: 'unknown'
                    ).replaceFirst('^origin/', '')

                    env.GIT_COMMIT_SHORT = sh(
                        script: 'git rev-parse --short=12 HEAD',
                        returnStdout: true
                    ).trim()

                    env.TEST_IMAGE =
                        "${env.APP_NAME}-test:${env.GIT_COMMIT_SHORT}"

                    env.BUILD_IMAGE =
                        "${env.APP_NAME}:${env.GIT_COMMIT_SHORT}"
                }

                echo "Branch : ${env.CURRENT_BRANCH}"
                echo "Commit : ${env.GIT_COMMIT_SHORT}"
            }
        }


        // =====================================
        // 2. PREFLIGHT
        // =====================================

        stage('Preflight') {
            steps {

                sh '''
                    set -eu

                    echo "======================================"
                    echo "Environment Check"
                    echo "======================================"

                    echo ""
                    echo "User:"
                    whoami

                    echo ""
                    echo "Git:"
                    git --version

                    echo ""
                    echo "Docker CLI:"
                    docker --version

                    echo ""
                    echo "Docker Engine:"
                    docker info > /dev/null
                    echo "Docker Engine accessible."

                    echo ""
                    echo "Docker Compose:"
                    docker compose version

                    echo ""
                    echo "Preflight passed."
                '''
            }
        }


        // =====================================
        // 3. UNIT TEST
        // =====================================

        stage('Test') {

            steps {

                sh '''
                    set -eu

                    echo "======================================"
                    echo "Preparing Test Environment"
                    echo "======================================"

                    rm -rf test-results
                    mkdir -p test-results


                    echo "Building test runner image..."

                    docker build \
                        --target test \
                        --tag "${TEST_IMAGE}" \
                        .


                    echo "======================================"
                    echo "Running Unit Tests"
                    echo "======================================"

                    docker run \
                        --rm \
                        -v "${WORKSPACE}/test-results:/test-results" \
                        "${TEST_IMAGE}" \
                        dotnet test \
                            tests/TuteClass.Application.UnitTests/TuteClass.Application.UnitTests.csproj \
                            -c Release \
                            --no-restore \
                            --logger "junit;LogFilePath=/test-results/backend-tests.xml"
                '''
            }

            post {

                always {

                    junit(
                        testResults: 'test-results/*.xml',
                        allowEmptyResults: true,
                        keepLongStdio: true
                    )
                }
            }
        }


        // =====================================
        // 4. BUILD PRODUCTION IMAGE
        // =====================================

        stage('Build Image') {
            steps {

                sh '''
                    set -eu

                    echo "======================================"
                    echo "Building Production Image"
                    echo "======================================"

                    docker build \
                        --target final \
                        --tag "${BUILD_IMAGE}" \
                        .

                    echo "Image built:"
                    echo "${BUILD_IMAGE}"
                '''
            }
        }


        // =====================================
        // 5. VALIDATE DEPLOYMENT CONFIG
        // =====================================

        stage('Validate Compose') {
            steps {

                sh '''
                    set -eu

                    echo "======================================"
                    echo "Validating Docker Compose"
                    echo "======================================"

                    docker compose config -q

                    echo "Docker Compose configuration is valid."
                '''
            }
        }
    }


    // =========================================
    // POST PIPELINE
    // =========================================

    post {

        success {

            echo "======================================"
            echo "BACKEND CI SUCCESS"
            echo "======================================"

            echo "Branch : ${env.CURRENT_BRANCH}"
            echo "Commit : ${env.GIT_COMMIT_SHORT}"
            echo "Image  : ${env.BUILD_IMAGE}"
        }


        failure {

            echo "======================================"
            echo "BACKEND CI FAILED"
            echo "======================================"

            echo "Check the failed stage and Test Results."
        }


        always {

            sh '''
                echo "Cleaning temporary CI images..."

                if [ -n "${TEST_IMAGE:-}" ]; then
                    docker image rm \
                        "${TEST_IMAGE}" \
                        2>/dev/null || true
                fi

                if [ -n "${BUILD_IMAGE:-}" ]; then
                    docker image rm \
                        "${BUILD_IMAGE}" \
                        2>/dev/null || true
                fi
            '''
        }
    }
}